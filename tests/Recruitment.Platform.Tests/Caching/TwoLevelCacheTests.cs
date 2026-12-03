using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Time.Testing;
using Recruitment.Platform.Tests.Support;
using Recruitment.ServiceDefaults.Caching;

namespace Recruitment.Platform.Tests.Caching;

/// <summary>Дворівневий кеш: L1 (пам'ять) → L2 (Redis; тут — підставний IDistributedCache) → джерело.</summary>
public sealed class TwoLevelCacheTests
{
    private static readonly CacheEntryPolicy Policy = new("card", TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10));

    private readonly FlakyDistributedCache _redis = new();
    private int _sourceCalls;

    private Func<CancellationToken, Task<TestCard?>> Source(string title = "Senior .NET") => _ =>
    {
        Interlocked.Increment(ref _sourceCalls);
        return Task.FromResult<TestCard?>(new TestCard(1, title, 5200.50m));
    };

    [Fact]
    public async Task Repeated_read_is_served_from_memory_without_redis_or_database()
    {
        await using var host = CacheTestHost.Create(_redis);

        var first = await host.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(), Policy, CancellationToken.None);
        var second = await host.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(), Policy, CancellationToken.None);

        Assert.Same(first, second);                     // L1 тримає сам об'єкт
        Assert.Equal(1, _sourceCalls);                  // база — лише раз
        Assert.Equal(1, _redis.Count("get"));           // Redis — лише на першому промаху
        Assert.Equal(1, _redis.Count("set"));           // значення записано в L2 на зворотному шляху
        Assert.Equal(1, host.Metrics.Snapshot().L1Hits);
    }

    [Fact]
    public async Task Another_instance_reads_from_redis_and_fills_its_own_memory()
    {
        await using var instanceA = CacheTestHost.Create(_redis);
        await using var instanceB = CacheTestHost.Create(_redis); // інша репліка: свій L1, спільний L2

        await instanceA.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(), Policy, CancellationToken.None);
        var fromRedis = await instanceB.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(), Policy, CancellationToken.None);
        var fromMemory = await instanceB.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(), Policy, CancellationToken.None);

        Assert.Equal(1, _sourceCalls);
        Assert.Equal(new TestCard(1, "Senior .NET", 5200.50m), fromRedis); // JSON → той самий DTO, decimal без втрат
        Assert.Same(fromRedis, fromMemory);
        var stats = instanceB.Metrics.Snapshot();
        Assert.Equal((1, 1, 1), (stats.L2Hits, stats.L1Hits, stats.L1Misses));
    }

    [Fact]
    public async Task Invalidation_removes_both_levels_so_the_next_read_sees_new_data()
    {
        await using var host = CacheTestHost.Create(_redis);
        await host.Cache.GetOrCreateAsync("catalog:vacancy:1", Source("Old title"), Policy, CancellationToken.None);

        await host.Cache.InvalidateAsync("catalog:vacancy:1", "VacancyUpdated", CancellationToken.None);
        var fresh = await host.Cache.GetOrCreateAsync("catalog:vacancy:1", Source("New title"), Policy, CancellationToken.None);

        Assert.Equal("New title", fresh!.Title);
        Assert.Equal(2, _sourceCalls);
        Assert.Equal(1, _redis.Count("remove"));
        Assert.Equal(1, host.Metrics.Snapshot().Invalidations);
    }

    [Fact]
    public async Task Missing_and_uncacheable_values_are_not_stored()
    {
        await using var host = CacheTestHost.Create(_redis);

        Assert.Null(await host.Cache.GetOrCreateAsync<TestCard>("catalog:vacancy:404",
            _ => Task.FromResult<TestCard?>(null), Policy, CancellationToken.None));
        await host.Cache.GetOrCreateAsync("aggregator:card:1", Source(), Policy, CancellationToken.None,
            cacheIf: _ => false); // наприклад, часткова агрегована відповідь

        Assert.Equal(0, _redis.Count("set"));
        Assert.Equal(0, host.Memory.GetCurrentStatistics()!.CurrentEntryCount);
    }

    [Fact]
    public async Task Distributed_only_policy_skips_memory()
    {
        await using var host = CacheTestHost.Create(_redis);
        var policy = CacheEntryPolicy.DistributedOnly("application-card", TimeSpan.FromSeconds(30));

        await host.Cache.GetOrCreateAsync("aggregator:card:1", Source(), policy, CancellationToken.None);
        await host.Cache.GetOrCreateAsync("aggregator:card:1", Source(), policy, CancellationToken.None);

        Assert.Equal(1, _sourceCalls);
        Assert.Equal(2, _redis.Count("get")); // обидва рази — Redis, у пам'яті процесу копії немає
        Assert.Equal(0, host.Memory.GetCurrentStatistics()!.CurrentEntryCount);
    }

    [Fact]
    public async Task Unavailable_redis_falls_back_to_the_database_and_is_bypassed_for_a_while()
    {
        var time = FakeTime.Now();
        await using var host = CacheTestHost.Create(_redis, time);
        _redis.Fail = true;

        var card = await host.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(), Policy, CancellationToken.None);
        var callsAfterFailure = _redis.Calls.Count;
        await host.Cache.GetOrCreateAsync("catalog:vacancy:2", Source(), Policy, CancellationToken.None);

        Assert.NotNull(card);                                  // відповідь є — з бази, без винятку
        Assert.Equal(callsAfterFailure, _redis.Calls.Count);   // під час паузи Redis не смикаємо зовсім
        Assert.NotNull(host.Implementation.L2BypassedUntil);
        var health = await host.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync();
        Assert.Equal(HealthStatus.Degraded, health.Entries["cache"].Status); // Degraded, а не Unhealthy

        _redis.Fail = false;
        time.Advance(TimeSpan.FromSeconds(16));
        await host.Cache.GetOrCreateAsync("catalog:vacancy:3", Source(), Policy, CancellationToken.None);

        Assert.Null(host.Implementation.L2BypassedUntil);
        Assert.Contains("set catalog:vacancy:3", _redis.Calls);
    }

    [Fact]
    public async Task Hanging_redis_is_cut_off_by_the_timeout()
    {
        await using var host = CacheTestHost.Create(_redis,
            settings: new Dictionary<string, string?> { ["Caching:L2Timeout"] = "00:00:00.200" });
        _redis.Hang = true;

        var started = DateTime.UtcNow;
        var card = await host.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(), Policy, CancellationToken.None);

        Assert.NotNull(card);
        Assert.InRange(DateTime.UtcNow - started, TimeSpan.Zero, TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task Invalidation_during_a_redis_outage_is_applied_when_redis_returns()
    {
        var time = FakeTime.Now();
        await using var host = CacheTestHost.Create(_redis, time);
        await host.Cache.GetOrCreateAsync("catalog:vacancy:1", Source("Old title"), Policy, CancellationToken.None);

        _redis.Fail = true;
        await host.Cache.InvalidateAsync("catalog:vacancy:1", "VacancyUpdated", CancellationToken.None);
        Assert.NotNull(_redis.Peek("catalog:vacancy:1"));      // у «Redis» лишилось старе значення
        Assert.Equal(1, host.Implementation.PendingL2Removals);

        _redis.Fail = false;
        time.Advance(TimeSpan.FromSeconds(16));
        var fresh = await host.Cache.GetOrCreateAsync("catalog:vacancy:1", Source("New title"), Policy, CancellationToken.None);

        Assert.Equal("New title", fresh!.Title);               // а не застаріле значення з Redis
        Assert.Equal(0, host.Implementation.PendingL2Removals);
    }

    [Fact]
    public async Task Large_values_are_compressed_in_redis_and_read_back()
    {
        var settings = new Dictionary<string, string?> { ["Caching:CompressionThresholdBytes"] = "256" };
        await using var writer = CacheTestHost.Create(_redis, settings: settings);
        await using var reader = CacheTestHost.Create(_redis, settings: settings);
        var description = string.Concat(Enumerable.Repeat("Senior .NET developer with Azure. ", 50));

        await writer.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(description), Policy, CancellationToken.None);
        var stored = _redis.Peek("catalog:vacancy:1")!;
        var read = await reader.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(), Policy, CancellationToken.None);

        Assert.Equal(0x01, stored[0]);                                  // маркер Brotli
        Assert.True(stored.Length < Encoding.UTF8.GetByteCount(description) / 4);
        Assert.Equal(description, read!.Title);
        Assert.Equal(1, _sourceCalls);
    }

    [Fact]
    public async Task Version_bump_starts_a_new_generation_of_list_keys()
    {
        await using var host = CacheTestHost.Create(_redis);

        var v1 = await host.Cache.GetVersionAsync("catalog:vacancies:version", CancellationToken.None);
        var again = await host.Cache.GetVersionAsync("catalog:vacancies:version", CancellationToken.None);
        await host.Cache.BumpVersionAsync("catalog:vacancies:version", "VacancyCreated", CancellationToken.None);
        var v2 = await host.Cache.GetVersionAsync("catalog:vacancies:version", CancellationToken.None);

        Assert.Equal(v1, again);
        Assert.NotEqual(v1, v2);
        Assert.Equal(v2, Encoding.UTF8.GetString(_redis.Peek("catalog:vacancies:version")!)); // спільна для реплік
    }

    [Fact]
    public async Task Hits_and_misses_are_exported_as_metrics_per_level()
    {
        await using var host = CacheTestHost.Create(_redis);
        var meterFactory = host.Services.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>();
        _ = host.Metrics; // створює Meter
        using var hits = new MetricCollector<long>(meterFactory, CacheMetrics.MeterName, "cache.hits");
        using var misses = new MetricCollector<long>(meterFactory, CacheMetrics.MeterName, "cache.misses");

        await host.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(), Policy, CancellationToken.None); // L1 miss, L2 miss
        await host.Cache.GetOrCreateAsync("catalog:vacancy:1", Source(), Policy, CancellationToken.None); // L1 hit

        var hit = Assert.Single(hits.GetMeasurementSnapshot());
        Assert.Equal("L1", hit.Tags["cache.level"]);
        Assert.Equal("card", hit.Tags["cache.entry"]);
        Assert.Equal("background", hit.Tags["cache.transport"]); // поза HTTP-запитом
        Assert.Equal(["L1", "L2"], misses.GetMeasurementSnapshot().Select(m => (string)m.Tags["cache.level"]!).Order());
        Assert.Equal(0.5, host.Metrics.HitRatio(CacheLevel.L1));
    }

    [Fact]
    public void L1_ttl_must_be_shorter_than_l2_ttl()
    {
        Assert.Throws<ArgumentException>(() => new CacheEntryPolicy("bad", TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10)));
        Assert.Throws<ArgumentException>(() =>
            new CacheEntryPolicy("bad", TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), l1Sliding: TimeSpan.FromMinutes(2)));
        Assert.Null(CacheEntryPolicy.DistributedOnly("ok", TimeSpan.FromSeconds(30)).L1Ttl);
    }

    [Fact]
    public async Task Memory_limit_evicts_entries_instead_of_growing()
    {
        // 1 КБ на запис, ліміт 3 КБ: четвертий запис змушує IMemoryCache витіснити старіші.
        await using var host = CacheTestHost.Create(_redis,
            settings: new Dictionary<string, string?> { ["Caching:L1SizeLimitKb"] = "3" });

        for (var id = 1; id <= 6; id++)
        {
            await host.Cache.GetOrCreateAsync($"catalog:vacancy:{id}", Source(), Policy, CancellationToken.None);
            await Task.Delay(20); // компакція IMemoryCache — у фоні
        }

        Assert.InRange(host.Memory.GetCurrentStatistics()!.CurrentEstimatedSize ?? 0, 0, 3);
    }
}
