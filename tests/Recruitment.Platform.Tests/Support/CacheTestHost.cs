using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Recruitment.ServiceDefaults.Caching;

namespace Recruitment.Platform.Tests.Support;

/// <summary>
/// Кеш так, як його збирає сервіс: <c>builder.AddTwoLevelCache()</c>. L2 і час можна підмінити (недоступний Redis,
/// плин часу для circuit breaker); з рядком підключення <c>ConnectionStrings:redis</c> — справжній Redis.
/// </summary>
public sealed class CacheTestHost : IAsyncDisposable
{
    private readonly IHost _host;

    private CacheTestHost(IHost host) => _host = host;

    public IServiceProvider Services => _host.Services;

    public ITwoLevelCache Cache => _host.Services.GetRequiredService<ITwoLevelCache>();

    public TwoLevelCache Implementation => _host.Services.GetRequiredService<TwoLevelCache>();

    public CacheMetrics Metrics => _host.Services.GetRequiredService<CacheMetrics>();

    public IMemoryCache Memory => _host.Services.GetRequiredService<IMemoryCache>();

    public static CacheTestHost Create(IDistributedCache? l2 = null, TimeProvider? time = null,
        IDictionary<string, string?>? settings = null, string applicationName = "cache-tests")
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
            EnvironmentName = Environments.Development,
            ApplicationName = applicationName,
        });
        builder.Configuration.AddInMemoryCollection(settings ?? new Dictionary<string, string?>());
        builder.Services.AddLogging();
        builder.Services.AddHttpContextAccessor();

        // Раніше за AddTwoLevelCache: там TryAdd, тож підміни лишаються.
        if (l2 is not null)
        {
            builder.Services.AddSingleton(l2);
        }

        builder.Services.AddSingleton(time ?? TimeProvider.System);
        builder.AddTwoLevelCache();
        return new CacheTestHost(builder.Build());
    }

    public Task StartAsync() => _host.StartAsync();

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync();
        _host.Dispose();
    }
}

/// <summary>IDistributedCache, що рахує звернення й уміє «впасти» (Fail) або «зависнути» (Hang), як недоступний Redis.</summary>
public sealed class FlakyDistributedCache : IDistributedCache
{
    private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

    public bool Fail { get; set; }
    public bool Hang { get; set; }
    public ConcurrentQueue<string> Calls { get; } = new();

    public int Count(string operation) => Calls.Count(c => c.StartsWith(operation + " ", StringComparison.Ordinal));

    /// <summary>Те, що реально лежить у «Redis», в обхід лічильників і збоїв.</summary>
    public byte[]? Peek(string key) => _inner.Get(key);

    public byte[]? Get(string key) => GetAsync(key).GetAwaiter().GetResult();

    public Task<byte[]?> GetAsync(string key, CancellationToken token = default) =>
        Call("get", key) ?? _inner.GetAsync(key, token);

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) =>
        SetAsync(key, value, options).GetAwaiter().GetResult();

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) =>
        Call<byte[]?>("set", key) ?? _inner.SetAsync(key, value, options, token);

    public void Refresh(string key) => _inner.Refresh(key);

    public Task RefreshAsync(string key, CancellationToken token = default) => _inner.RefreshAsync(key, token);

    public void Remove(string key) => RemoveAsync(key).GetAwaiter().GetResult();

    public Task RemoveAsync(string key, CancellationToken token = default) =>
        Call<byte[]?>("remove", key) ?? _inner.RemoveAsync(key, token);

    private Task<byte[]?>? Call(string operation, string key) => Call<byte[]?>(operation, key);

    private Task<T>? Call<T>(string operation, string key)
    {
        Calls.Enqueue($"{operation} {key}");
        if (Hang)
        {
            return new TaskCompletionSource<T>().Task; // ніколи не завершиться — як Redis за проксі, що не відповідає
        }

        return Fail ? Task.FromException<T>(new InvalidOperationException("Redis is down (test)")) : null;
    }
}

public sealed record TestCard(int Id, string Title, decimal Salary);

public static class FakeTime
{
    public static FakeTimeProvider Now() => new(DateTimeOffset.UtcNow);
}
