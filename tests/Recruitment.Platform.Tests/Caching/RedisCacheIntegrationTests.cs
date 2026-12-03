using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Caching.Distributed;
using Recruitment.Platform.Tests.Support;
using Recruitment.ServiceDefaults.Caching;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Recruitment.Platform.Tests.Caching;

/// <summary>
/// Справжній Redis (Testcontainers) через ту саму Aspire-інтеграцію, що й у сервісах (<c>AddRedisDistributedCache</c>
/// з рядком підключення <c>ConnectionStrings:redis</c>). Два хости — дві репліки сервісу зі спільним Redis.
/// </summary>
public sealed class RedisCacheIntegrationTests : IAsyncLifetime
{
    private static readonly CacheEntryPolicy Policy = new("vacancy", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30));

    private readonly RedisContainer _redis = new RedisBuilder("redis:7.4").Build();

    public Task InitializeAsync() => _redis.StartAsync();

    public Task DisposeAsync() => _redis.DisposeAsync().AsTask();

    [Fact]
    public async Task Replicas_share_redis_and_invalidation_reaches_the_memory_of_the_other_replica()
    {
        await using var replicaA = await StartReplicaAsync();
        await using var replicaB = await StartReplicaAsync();
        var sourceCalls = 0;
        Func<CancellationToken, Task<TestCard?>> Source(string title) => _ =>
        {
            Interlocked.Increment(ref sourceCalls);
            return Task.FromResult<TestCard?>(new TestCard(1, title, 4500m));
        };

        await replicaA.Cache.GetOrCreateAsync("catalog:vacancy:1", Source("Old"), Policy, CancellationToken.None);
        var onB = await replicaB.Cache.GetOrCreateAsync("catalog:vacancy:1", Source("Old"), Policy, CancellationToken.None);
        Assert.Equal(1, sourceCalls);                                     // B взяв значення з Redis
        Assert.True(replicaB.Memory.TryGetValue("catalog:vacancy:1", out _)); // і поклав у свій L1
        Assert.Equal("Old", onB!.Title);

        // Запис на репліці A: її L1 і Redis очищено синхронно, L1 репліки B — через pub/sub.
        await replicaA.Cache.InvalidateAsync("catalog:vacancy:1", "VacancyUpdated", CancellationToken.None);
        await WaitUntilAsync(() => !replicaB.Memory.TryGetValue("catalog:vacancy:1", out _));

        var fresh = await replicaB.Cache.GetOrCreateAsync("catalog:vacancy:1", Source("New"), Policy, CancellationToken.None);
        Assert.Equal("New", fresh!.Title);
        Assert.Equal(2, sourceCalls);
    }

    [Fact]
    public async Task Values_are_stored_in_redis_under_the_service_prefixed_key_with_ttl()
    {
        await using var replica = await StartReplicaAsync();

        await replica.Cache.GetOrCreateAsync("catalog:vacancy:7",
            _ => Task.FromResult<TestCard?>(new TestCard(7, "DevOps", 4000m)), Policy, CancellationToken.None);

        var redis = replica.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var ttl = await redis.KeyTimeToLiveAsync("catalog:vacancy:7");
        Assert.InRange(ttl!.Value, TimeSpan.FromMinutes(29), TimeSpan.FromMinutes(30)); // L2 TTL політики
        var json = await replica.Services.GetRequiredService<IDistributedCache>().GetStringAsync("catalog:vacancy:7");
        Assert.Contains("\"title\":\"DevOps\"", json);
    }

    private async Task<CacheTestHost> StartReplicaAsync()
    {
        var host = CacheTestHost.Create(settings: new Dictionary<string, string?>
        {
            ["ConnectionStrings:redis"] = _redis.GetConnectionString(),
        });
        await host.StartAsync();
        var bus = host.Services.GetRequiredService<CacheInvalidationBus>();
        await WaitUntilAsync(() => bus.State == "subscribed");
        return host;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Condition was not met in 10 s");
            await Task.Delay(50);
        }
    }
}
