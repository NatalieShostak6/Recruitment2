using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Recruitment.ServiceDefaults.Caching;

/// <summary>
/// Реалізація <see cref="ITwoLevelCache"/>: L1 — <see cref="IMemoryCache"/> з лімітом розміру, L2 —
/// <see cref="IDistributedCache"/> (Redis через Aspire; без Redis — пам'ять процесу).
/// <para>
/// <b>Redis недоступний</b> — сервіс працює далі, лише повільніше: операція L2 чекає не довше
/// <see cref="TwoLevelCacheOptions.L2Timeout"/>, після помилки L2 пропускається на
/// <see cref="TwoLevelCacheOptions.L2BreakDuration"/> (L1 → база), а інвалідації, які не вдалося виконати в Redis,
/// запам'ятовуються й виконуються, щойно Redis повернеться (інакше він віддав би застарілі дані).
/// </para>
/// <para>
/// У L1 лежить сам об'єкт (без серіалізації — найшвидше), у L2 — JSON (System.Text.Json), великі значення стискаються
/// Brotli. Кешовані об'єкти спільні для всіх запитів — їх не змінюють (DTO лише для читання).
/// </para>
/// </summary>
public sealed class TwoLevelCache(
    IMemoryCache memory,
    IDistributedCache distributed,
    CacheInvalidationBus bus,
    CacheMetrics metrics,
    CacheOutcomeTracker tracker,
    IOptions<TwoLevelCacheOptions> options,
    TimeProvider time,
    ILogger<TwoLevelCache> logger) : ITwoLevelCache
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }, // enum рядками — у redis-cli значення читабельні
    };

    private const byte BrotliMarker = 0x01; // JSON ніколи не починається з байта 0x01
    private const int MaxPendingRemovals = 10_000;
    private static readonly CacheEntryPolicy VersionPolicy = new("version", TimeSpan.FromSeconds(30), TimeSpan.FromDays(7));

    private readonly TwoLevelCacheOptions _options = options.Value;
    private readonly ConcurrentDictionary<string, byte> _pendingL2Removals = new();
    private readonly SemaphoreSlim _flushLock = new(1, 1);
    private long _l2RetryAtTicks; // 0 — Redis доступний; інакше — коли пробувати знову

    /// <summary>Тип реалізації L2: RedisCache або MemoryDistributedCache (без Redis).</summary>
    public string L2Backend => distributed.GetType().Name;

    public DateTimeOffset? L2BypassedUntil =>
        Interlocked.Read(ref _l2RetryAtTicks) is var ticks and > 0 ? new DateTimeOffset(ticks, TimeSpan.Zero) : null;

    public int PendingL2Removals => _pendingL2Removals.Count;

    public async Task<T?> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T?>> factory,
        CacheEntryPolicy policy, CancellationToken cancellationToken, Func<T, bool>? cacheIf = null) where T : class
    {
        var transport = tracker.Transport;

        // ---- L1: пам'ять процесу ----
        if (policy.UsesL1)
        {
            var started = Stopwatch.GetTimestamp();
            if (memory.TryGetValue(key, out L1Entry? entry) && entry?.Value is T fromMemory)
            {
                metrics.Duration(CacheLevel.L1, "get", "hit", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                metrics.Hit(CacheLevel.L1, policy.Name, transport);
                tracker.Record(policy.Name, "HIT-L1");
                logger.LogDebug(
                    "Cache hit {CacheKey} on {CacheLevel} ({CacheEntry}, {Transport}): {SizeBytes} bytes, expires in {TtlSeconds} s",
                    key, "L1", policy.Name, transport, entry.SizeBytes,
                    Math.Max(0, (int)(entry.ExpiresAt - time.GetUtcNow()).TotalSeconds));
                return fromMemory;
            }

            metrics.Duration(CacheLevel.L1, "get", "miss", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            metrics.Miss(CacheLevel.L1, policy.Name, transport);
        }

        // ---- L2: Redis ----
        var payload = await ReadL2Async(key, cancellationToken);
        if (payload is not null && TryDeserialize<T>(key, payload) is { } fromRedis)
        {
            metrics.Hit(CacheLevel.L2, policy.Name, transport);
            tracker.Record(policy.Name, "HIT-L2");
            SetL1(key, fromRedis, policy, payload.Length);
            logger.LogDebug(
                "Cache hit {CacheKey} on {CacheLevel} ({CacheEntry}, {Transport}): {SizeBytes} bytes, L2 TTL {L2TtlSeconds} s; copied to L1 for {L1TtlSeconds} s",
                key, "L2", policy.Name, transport, payload.Length, (int)policy.L2Ttl.TotalSeconds,
                (int)(policy.L1Ttl?.TotalSeconds ?? 0));
            return fromRedis;
        }

        metrics.Miss(CacheLevel.L2, policy.Name, transport);

        // ---- джерело (база даних / інші сервіси) ----
        var sourceStarted = Stopwatch.GetTimestamp();
        var value = await factory(cancellationToken);
        var sourceMs = Math.Round(Stopwatch.GetElapsedTime(sourceStarted).TotalMilliseconds, 1);
        tracker.Record(policy.Name, "MISS");

        if (value is null)
        {
            logger.LogDebug("Cache miss {CacheKey} ({CacheEntry}, {Transport}): source returned nothing in {SourceMs} ms, not cached",
                key, policy.Name, transport, sourceMs);
            return null;
        }

        if (cacheIf is not null && !cacheIf(value))
        {
            logger.LogDebug("Cache miss {CacheKey} ({CacheEntry}, {Transport}): loaded from source in {SourceMs} ms, not cacheable",
                key, policy.Name, transport, sourceMs);
            return value;
        }

        var bytes = Serialize(value, out var jsonBytes);
        await WriteL2Async(key, bytes, policy, cancellationToken);
        SetL1(key, value, policy, jsonBytes);
        logger.LogDebug(
            "Cache miss {CacheKey} ({CacheEntry}, {Transport}): loaded from source in {SourceMs} ms, stored {SizeBytes} bytes (L1 TTL {L1TtlSeconds} s, L2 TTL {L2TtlSeconds} s)",
            key, policy.Name, transport, sourceMs, bytes.Length, (int)(policy.L1Ttl?.TotalSeconds ?? 0),
            (int)policy.L2Ttl.TotalSeconds);
        return value;
    }

    public async Task SetAsync<T>(string key, T value, CacheEntryPolicy policy, CancellationToken cancellationToken)
        where T : class
    {
        var bytes = Serialize(value, out var jsonBytes);
        await WriteL2Async(key, bytes, policy, cancellationToken);
        SetL1(key, value, policy, jsonBytes);
        logger.LogDebug("Cache set {CacheKey} ({CacheEntry}): {SizeBytes} bytes", key, policy.Name, bytes.Length);
    }

    public async Task InvalidateAsync(IReadOnlyCollection<string> keys, string reason, CancellationToken cancellationToken)
    {
        if (keys.Count == 0)
        {
            return;
        }

        foreach (var key in keys)
        {
            memory.Remove(key);
        }

        // Дані в базі ВЖЕ змінено: інвалідацію не скасовуємо навіть тоді, коли клієнт розірвав з'єднання,
        // тому — CancellationToken.None (тривалість обмежує L2Timeout).
        foreach (var key in keys)
        {
            await RemoveL2Async(key);
        }

        metrics.Invalidated(keys.Count, reason, remote: false);
        logger.LogInformation("Cache invalidated {CacheKeys}, reason {Reason}", keys, reason);
        await bus.PublishAsync(keys, reason);
    }

    public async Task<string> GetVersionAsync(string versionKey, CancellationToken cancellationToken)
    {
        if (memory.TryGetValue(versionKey, out L1Entry? entry) && entry?.Value is string cached)
        {
            return cached;
        }

        var version = await ReadL2Async(versionKey, cancellationToken) is { } bytes
            ? System.Text.Encoding.UTF8.GetString(bytes)
            : null;
        if (version is null)
        {
            version = NewVersion();
            await WriteL2Async(versionKey, System.Text.Encoding.UTF8.GetBytes(version), VersionPolicy, cancellationToken);
        }

        SetL1(versionKey, version, VersionPolicy, version.Length);
        return version;
    }

    public async Task BumpVersionAsync(string versionKey, string reason, CancellationToken cancellationToken)
    {
        var version = NewVersion();
        SetL1(versionKey, version, VersionPolicy, version.Length);
        if (!await WriteL2Async(versionKey, System.Text.Encoding.UTF8.GetBytes(version), VersionPolicy, CancellationToken.None))
        {
            // Redis не записав нову версію — коли повернеться, стару треба прибрати.
            QueueRemoval(versionKey);
        }

        metrics.Invalidated(1, reason, remote: false);
        logger.LogInformation("Cache version {CacheKey} bumped to {CacheVersion}, reason {Reason}", versionKey, version, reason);
        await bus.PublishAsync([versionKey], reason);
    }

    // ---------- L1 ----------

    private void SetL1(string key, object value, CacheEntryPolicy policy, int sizeBytes)
    {
        if (policy.L1Ttl is not { } ttl)
        {
            return;
        }

        var entryOptions = new MemoryCacheEntryOptions
        {
            Size = Math.Max(1, (sizeBytes + 1023) / 1024), // у КБ — див. TwoLevelCacheOptions.L1SizeLimitKb
            AbsoluteExpirationRelativeToNow = ttl,
            SlidingExpiration = policy.L1Sliding,
            Priority = policy.Priority,
        };
        entryOptions.RegisterPostEvictionCallback(OnEvicted);
        memory.Set(key, new L1Entry(value, sizeBytes, time.GetUtcNow() + ttl), entryOptions);
    }

    private void OnEvicted(object key, object? value, EvictionReason reason, object? state)
    {
        metrics.Evicted(reason);
        if (reason is EvictionReason.Capacity or EvictionReason.Expired)
        {
            logger.LogDebug("Cache entry {CacheKey} evicted from L1: {EvictionReason}", key, reason);
        }
    }

    // ---------- L2 ----------

    private async Task<byte[]?> ReadL2Async(string key, CancellationToken cancellationToken)
    {
        if (!await L2ReadyAsync())
        {
            return null;
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            var bytes = await distributed.GetAsync(key, cancellationToken).WaitAsync(_options.L2Timeout, cancellationToken);
            metrics.Duration(CacheLevel.L2, "get", bytes is null ? "miss" : "hit",
                Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return bytes;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            metrics.Duration(CacheLevel.L2, "get", "error", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            TripL2(exception, "get", key);
            return null;
        }
    }

    private async Task<bool> WriteL2Async(string key, byte[] bytes, CacheEntryPolicy policy,
        CancellationToken cancellationToken)
    {
        if (!await L2ReadyAsync())
        {
            return false;
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            await distributed.SetAsync(key, bytes,
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = policy.L2Ttl }, cancellationToken)
                .WaitAsync(_options.L2Timeout, cancellationToken);
            metrics.Duration(CacheLevel.L2, "set", "ok", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            metrics.Duration(CacheLevel.L2, "set", "error", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            TripL2(exception, "set", key);
            return false;
        }
    }

    private async Task RemoveL2Async(string key)
    {
        if (!await L2ReadyAsync() || !await TryRemoveL2Async(key))
        {
            QueueRemoval(key);
        }
    }

    private async Task<bool> TryRemoveL2Async(string key)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            await distributed.RemoveAsync(key, CancellationToken.None).WaitAsync(_options.L2Timeout);
            metrics.Duration(CacheLevel.L2, "remove", "ok", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return true;
        }
        catch (Exception exception)
        {
            metrics.Duration(CacheLevel.L2, "remove", "error", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            TripL2(exception, "remove", key);
            return false;
        }
    }

    /// <summary>
    /// Circuit breaker для Redis: після паузи — знову пробуємо; перед першою операцією спершу виконуємо
    /// інвалідації, накопичені за час недоступності.
    /// </summary>
    private async ValueTask<bool> L2ReadyAsync()
    {
        var retryAt = Interlocked.Read(ref _l2RetryAtTicks);
        if (retryAt != 0)
        {
            if (time.GetUtcNow().UtcTicks < retryAt)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _l2RetryAtTicks, 0, retryAt) == retryAt)
            {
                logger.LogInformation("Retrying L2 cache (Redis) after a {BreakSeconds} s pause",
                    (int)_options.L2BreakDuration.TotalSeconds);
            }
        }

        if (!_pendingL2Removals.IsEmpty && await _flushLock.WaitAsync(0))
        {
            try
            {
                var flushed = 0;
                foreach (var key in _pendingL2Removals.Keys)
                {
                    if (!await TryRemoveL2Async(key))
                    {
                        return false;
                    }

                    _pendingL2Removals.TryRemove(key, out _);
                    flushed++;
                }

                logger.LogInformation("L2 cache (Redis) is back: {Count} pending invalidations applied", flushed);
            }
            finally
            {
                _flushLock.Release();
            }
        }

        return Interlocked.Read(ref _l2RetryAtTicks) == 0;
    }

    private void TripL2(Exception exception, string operation, string key)
    {
        metrics.Error(operation);
        var retryAt = (time.GetUtcNow() + _options.L2BreakDuration).UtcTicks;
        if (Interlocked.Exchange(ref _l2RetryAtTicks, retryAt) == 0)
        {
            logger.LogWarning(exception,
                "L2 cache (Redis) failed on {CacheOperation} of {CacheKey}: {Reason}. Bypassing Redis for {BreakSeconds} s (L1 -> source)",
                operation, key, exception.GetType().Name, (int)_options.L2BreakDuration.TotalSeconds);
        }
    }

    private void QueueRemoval(string key)
    {
        if (_pendingL2Removals.Count < MaxPendingRemovals)
        {
            _pendingL2Removals.TryAdd(key, 0);
        }
        else
        {
            logger.LogWarning("Too many pending L2 invalidations; {CacheKey} will expire by TTL", key);
        }
    }

    // ---------- серіалізація ----------

    private byte[] Serialize<T>(T value, out int jsonBytes)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(value, Json);
        jsonBytes = json.Length;
        if (json.Length < _options.CompressionThresholdBytes)
        {
            return json;
        }

        using var output = new MemoryStream();
        output.WriteByte(BrotliMarker);
        using (var brotli = new BrotliStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            brotli.Write(json);
        }

        return output.ToArray();
    }

    private T? TryDeserialize<T>(string key, byte[] payload) where T : class
    {
        try
        {
            if (payload is [BrotliMarker, ..])
            {
                using var input = new MemoryStream(payload, 1, payload.Length - 1);
                using var brotli = new BrotliStream(input, CompressionMode.Decompress);
                return JsonSerializer.Deserialize<T>(brotli, Json);
            }

            return JsonSerializer.Deserialize<T>(payload, Json);
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or NotSupportedException)
        {
            // Наприклад, після зміни DTO в новій версії сервісу: запис просто перезавантажиться з джерела.
            logger.LogWarning(exception, "Cache entry {CacheKey} in L2 is unreadable as {Type}; reloading from source",
                key, typeof(T).Name);
            return null;
        }
    }

    private string NewVersion() =>
        $"{time.GetUtcNow().ToUnixTimeMilliseconds():x}{Convert.ToHexString(RandomNumberGenerator.GetBytes(2)).ToLowerInvariant()}";

    private sealed record L1Entry(object Value, int SizeBytes, DateTimeOffset ExpiresAt);
}
