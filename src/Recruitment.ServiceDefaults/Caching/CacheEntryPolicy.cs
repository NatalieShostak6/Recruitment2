using Microsoft.Extensions.Caching.Memory;

namespace Recruitment.ServiceDefaults.Caching;

/// <summary>
/// Політика кешування одного типу даних (сімейства ключів): терміни життя на обох рівнях і пріоритет у пам'яті.
/// <list type="bullet">
/// <item><b>L1</b> (IMemoryCache, у процесі) — найшвидший, але свій у кожного екземпляра сервісу, тому живе
/// <b>коротше</b> за L2: інакше застаріла копія в пам'яті пережила б оновлення в Redis. Це перевіряє конструктор.</item>
/// <item><b>L2</b> (Redis) — спільний для всіх екземплярів; довший TTL.</item>
/// <item>Sliding expiration — для даних, які часто запитують (запис живе, поки його читають, але не довше за
/// absolute L1); лише absolute — для довідників, що рідко змінюються.</item>
/// </list>
/// </summary>
public sealed record CacheEntryPolicy
{
    public CacheEntryPolicy(string name, TimeSpan? l1Ttl, TimeSpan l2Ttl, TimeSpan? l1Sliding = null,
        CacheItemPriority priority = CacheItemPriority.Normal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (l2Ttl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(l2Ttl), "L2 TTL must be positive.");
        }

        if (l1Ttl is { } l1 && (l1 <= TimeSpan.Zero || l1 >= l2Ttl))
        {
            throw new ArgumentException(
                $"L1 TTL ({l1}) must be positive and shorter than L2 TTL ({l2Ttl}) for '{name}': otherwise stale data " +
                "in process memory outlives an update in Redis.", nameof(l1Ttl));
        }

        if (l1Sliding is { } sliding && (l1Ttl is null || sliding <= TimeSpan.Zero || sliding > l1Ttl))
        {
            throw new ArgumentException($"Sliding L1 expiration of '{name}' must be within the absolute L1 TTL.",
                nameof(l1Sliding));
        }

        Name = name;
        L1Ttl = l1Ttl;
        L2Ttl = l2Ttl;
        L1Sliding = l1Sliding;
        Priority = priority;
    }

    /// <summary>Назва сімейства ключів для логів і тегу метрик <c>cache.entry</c> (vacancy, skills…), не сам ключ.</summary>
    public string Name { get; }

    /// <summary>Absolute TTL у пам'яті; <c>null</c> — L1 не використовується (лише Redis, як для агрегованих відповідей).</summary>
    public TimeSpan? L1Ttl { get; }

    public TimeSpan? L1Sliding { get; }

    public TimeSpan L2Ttl { get; }

    /// <summary>Пріоритет при витісненні з пам'яті через ліміт розміру: довідники — High.</summary>
    public CacheItemPriority Priority { get; }

    public bool UsesL1 => L1Ttl is not null;

    /// <summary>Лише розподілений кеш (Redis), без копії в пам'яті процесу.</summary>
    public static CacheEntryPolicy DistributedOnly(string name, TimeSpan ttl) => new(name, null, ttl);
}

/// <summary>Налаштування кешу (розділ <c>Caching</c> конфігурації).</summary>
public sealed class TwoLevelCacheOptions
{
    public const string SectionName = "Caching";

    /// <summary>
    /// Ліміт L1 у «одиницях» Size записів. Розмір запису = розмір серіалізованого JSON у КБ (мінімум 1), тож
    /// 65 536 ≈ 64 МБ: кеш не з'їсть усю пам'ять процесу; при перевищенні IMemoryCache витісняє записи
    /// (спершу з нижчим пріоритетом і ті, що довше не читали).
    /// </summary>
    public long L1SizeLimitKb { get; set; } = 65_536;

    /// <summary>
    /// Скільки чекати Redis. Локальний Redis відповідає за 1–2 мс; якщо він недоступний (зупинений контейнер приймає
    /// TCP на проксі Aspire, але не відповідає), чекати 5 с типового тайм-ауту StackExchange.Redis не варто.
    /// </summary>
    public TimeSpan L2Timeout { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Після помилки Redis рівень L2 пропускається стільки часу (простий circuit breaker): L1 → база.</summary>
    public TimeSpan L2BreakDuration { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Значення, більші за цей розмір, стискаються (Brotli) перед записом у Redis.</summary>
    public int CompressionThresholdBytes { get; set; } = 8 * 1024;
}
