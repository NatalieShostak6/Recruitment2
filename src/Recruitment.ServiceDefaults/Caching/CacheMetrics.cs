using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Caching.Memory;

namespace Recruitment.ServiceDefaults.Caching;

public enum CacheLevel
{
    L1,
    L2,
}

/// <summary>
/// Власні метрики кешу (Meter <c>Recruitment.Cache</c>, підключений у ServiceDefaults → вкладка Metrics Dashboard):
/// <list type="bullet">
/// <item><c>cache.hits</c> / <c>cache.misses</c> — лічильники з тегами <c>cache.level</c> (L1/L2),
/// <c>cache.entry</c> (сімейство ключів) і <c>cache.transport</c> (http/grpc/background);</item>
/// <item><c>cache.hit_ratio</c> — частка попадань окремо для L1 і L2 (від старту процесу);</item>
/// <item><c>cache.invalidations</c> (причина, локальна/віддалена), <c>cache.evictions</c> (причина витіснення з L1),
/// <c>cache.errors</c> (збої Redis);</item>
/// <item><c>cache.operation.duration</c> — тривалість операцій get/set/remove на кожному рівні;</item>
/// <item><c>cache.l1.entries</c>, <c>cache.l1.size</c> — кількість записів і зайнятий розмір L1 (КБ).</item>
/// </list>
/// Самі ключі в теги не потрапляють — лише сімейства: інакше кількість часових рядів росла б без меж.
/// </summary>
public sealed class CacheMetrics
{
    public const string MeterName = "Recruitment.Cache";

    private readonly Counter<long> _hits;
    private readonly Counter<long> _misses;
    private readonly Counter<long> _invalidations;
    private readonly Counter<long> _evictions;
    private readonly Counter<long> _errors;
    private readonly Histogram<double> _duration;

    // Для hit ratio і health check — сукупні значення з моменту старту.
    private readonly long[] _hitCounts = new long[2];
    private readonly long[] _missCounts = new long[2];
    private long _invalidationCount;
    private long _evictionCount;
    private long _errorCount;

    public CacheMetrics(IMeterFactory meterFactory, IMemoryCache memory)
    {
        var meter = meterFactory.Create(MeterName);
        _hits = meter.CreateCounter<long>("cache.hits", "{lookup}", "Cache lookups served by the cache level");
        _misses = meter.CreateCounter<long>("cache.misses", "{lookup}", "Cache lookups not found on the cache level");
        _invalidations = meter.CreateCounter<long>("cache.invalidations", "{key}", "Keys invalidated after data changes");
        _evictions = meter.CreateCounter<long>("cache.evictions", "{entry}", "Entries removed from the in-memory cache, by reason");
        _errors = meter.CreateCounter<long>("cache.errors", "{error}", "Failed distributed cache (Redis) operations");
        _duration = meter.CreateHistogram<double>("cache.operation.duration", "ms", "Duration of cache operations");

        meter.CreateObservableGauge("cache.hit_ratio", () => new[]
        {
            new Measurement<double>(HitRatio(CacheLevel.L1), new KeyValuePair<string, object?>("cache.level", "L1")),
            new Measurement<double>(HitRatio(CacheLevel.L2), new KeyValuePair<string, object?>("cache.level", "L2")),
        }, description: "Share of lookups served by the cache level since the process started");
        meter.CreateObservableGauge("cache.l1.entries", () => memory.GetCurrentStatistics()?.CurrentEntryCount ?? 0,
            "{entry}", "Entries in the in-memory cache");
        meter.CreateObservableGauge("cache.l1.size", () => memory.GetCurrentStatistics()?.CurrentEstimatedSize ?? 0,
            "KiBy", "Estimated size of the in-memory cache");
    }

    public void Hit(CacheLevel level, string entry, string transport)
    {
        Interlocked.Increment(ref _hitCounts[(int)level]);
        _hits.Add(1, Tags(level, entry, transport));
    }

    public void Miss(CacheLevel level, string entry, string transport)
    {
        Interlocked.Increment(ref _missCounts[(int)level]);
        _misses.Add(1, Tags(level, entry, transport));
    }

    public void Invalidated(int keys, string reason, bool remote)
    {
        Interlocked.Add(ref _invalidationCount, keys);
        _invalidations.Add(keys, new TagList { { "cache.reason", reason }, { "cache.origin", remote ? "remote" : "local" } });
    }

    /// <summary>
    /// Метрика — усі вилучення з причиною (Removed — інвалідація, Replaced — перезапис, Expired, Capacity);
    /// лічильник для health check — лише справжні витіснення: TTL і переповнення SizeLimit.
    /// </summary>
    public void Evicted(EvictionReason reason)
    {
        if (reason is EvictionReason.Expired or EvictionReason.Capacity or EvictionReason.TokenExpired)
        {
            Interlocked.Increment(ref _evictionCount);
        }

        _evictions.Add(1, new KeyValuePair<string, object?>("cache.eviction_reason", reason.ToString()));
    }

    public void Error(string operation)
    {
        Interlocked.Increment(ref _errorCount);
        _errors.Add(1, new TagList { { "cache.level", "L2" }, { "cache.operation", operation } });
    }

    public void Duration(CacheLevel level, string operation, string outcome, double elapsedMs) =>
        _duration.Record(elapsedMs, new TagList
        {
            { "cache.level", level.ToString() }, { "cache.operation", operation }, { "cache.outcome", outcome },
        });

    public double HitRatio(CacheLevel level)
    {
        var hits = Interlocked.Read(ref _hitCounts[(int)level]);
        var total = hits + Interlocked.Read(ref _missCounts[(int)level]);
        return total == 0 ? 0 : Math.Round((double)hits / total, 4);
    }

    public CacheStatistics Snapshot() => new(
        Interlocked.Read(ref _hitCounts[0]), Interlocked.Read(ref _missCounts[0]), HitRatio(CacheLevel.L1),
        Interlocked.Read(ref _hitCounts[1]), Interlocked.Read(ref _missCounts[1]), HitRatio(CacheLevel.L2),
        Interlocked.Read(ref _invalidationCount), Interlocked.Read(ref _evictionCount), Interlocked.Read(ref _errorCount));

    private static TagList Tags(CacheLevel level, string entry, string transport) => new()
    {
        { "cache.level", level.ToString() }, { "cache.entry", entry }, { "cache.transport", transport },
    };
}

/// <summary>Сукупна статистика кешу для health check.</summary>
public sealed record CacheStatistics(
    long L1Hits, long L1Misses, double L1HitRatio,
    long L2Hits, long L2Misses, double L2HitRatio,
    long Invalidations, long Evictions, long L2Errors);
