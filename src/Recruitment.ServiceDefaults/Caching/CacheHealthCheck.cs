using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace Recruitment.ServiceDefaults.Caching;

/// <summary>
/// Стан і статистика кешу в <c>/health</c>: частка попадань L1/L2, кількість і розмір записів L1, інвалідації,
/// витіснення, збої Redis. Redis недоступний → <b>Degraded</b>, а не Unhealthy: сервіс відповідає (L1 → база), лише
/// повільніше, — тому типова перевірка Aspire-інтеграції Redis (яка дала б Unhealthy) вимкнена.
/// </summary>
public sealed class CacheHealthCheck(
    TwoLevelCache cache,
    CacheMetrics metrics,
    IMemoryCache memory,
    CacheInvalidationBus bus,
    IServiceProvider services) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var stats = metrics.Snapshot();
        var l1 = memory.GetCurrentStatistics();
        var redis = services.GetService<IConnectionMultiplexer>();
        var bypassedUntil = cache.L2BypassedUntil;

        var data = new Dictionary<string, object>
        {
            ["l1.entries"] = l1?.CurrentEntryCount ?? 0,
            ["l1.sizeKb"] = l1?.CurrentEstimatedSize ?? 0,
            ["l1.hits"] = stats.L1Hits,
            ["l1.misses"] = stats.L1Misses,
            ["l1.hitRatio"] = stats.L1HitRatio,
            ["l2.backend"] = cache.L2Backend,
            ["l2.hits"] = stats.L2Hits,
            ["l2.misses"] = stats.L2Misses,
            ["l2.hitRatio"] = stats.L2HitRatio,
            ["l2.errors"] = stats.L2Errors,
            ["l2.pendingInvalidations"] = cache.PendingL2Removals,
            ["invalidations"] = stats.Invalidations,
            ["evictions"] = stats.Evictions,
            ["pubsub"] = bus.State,
        };

        if (redis is { IsConnected: false })
        {
            return Task.FromResult(HealthCheckResult.Degraded(
                "Redis is not connected: lookups go L1 -> database.", data: data));
        }

        if (bypassedUntil is { } until)
        {
            data["l2.bypassedUntil"] = until.ToString("O");
            return Task.FromResult(HealthCheckResult.Degraded(
                "Redis failed recently and is bypassed: lookups go L1 -> database.", data: data));
        }

        return Task.FromResult(HealthCheckResult.Healthy($"L1 + {cache.L2Backend}", data));
    }
}
