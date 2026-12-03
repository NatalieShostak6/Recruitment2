namespace Recruitment.ServiceDefaults.Caching;

/// <summary>
/// Дворівневий кеш у стилі cache-aside: <b>L1</b> (IMemoryCache) → <b>L2</b> (Redis через IDistributedCache) → джерело
/// (база). Кожен рівень заповнюється на зворотному шляху. Ключі мають передбачувану схему з префіксом сервісу
/// (<c>catalog:vacancy:42</c>, <c>hiring:candidate:7</c>) — так їх легко інвалідувати, а сервіси не заважають один
/// одному в спільному Redis.
/// </summary>
public interface ITwoLevelCache
{
    /// <summary>
    /// Значення з L1, інакше з L2 (і покласти в L1), інакше з <paramref name="factory"/> (і покласти в обидва рівні).
    /// <c>null</c> від джерела не кешується. <paramref name="cacheIf"/> = false — значення повертається, але не
    /// кешується (наприклад, часткова агрегована відповідь).
    /// </summary>
    Task<T?> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T?>> factory, CacheEntryPolicy policy,
        CancellationToken cancellationToken, Func<T, bool>? cacheIf = null) where T : class;

    /// <summary>Записати значення в обидва рівні (прогрівання кешу, примусове оновлення).</summary>
    Task SetAsync<T>(string key, T value, CacheEntryPolicy policy, CancellationToken cancellationToken) where T : class;

    /// <summary>
    /// Дані за ключами змінилися: видалити з L1 і L2 цього сервісу та повідомити інші екземпляри й сервіси через
    /// Redis pub/sub (вони приберуть свої копії з L1). Викликається СИНХРОННО з операцією запису — одразу після
    /// SaveChanges, до відповіді клієнтові.
    /// </summary>
    Task InvalidateAsync(IReadOnlyCollection<string> keys, string reason, CancellationToken cancellationToken);

    /// <summary>
    /// Поточна версія сімейства ключів (наприклад, усіх сторінок списку вакансій). Версія входить у ключі сімейства,
    /// тож одна зміна версії «інвалідує» необмежену кількість ключів (усі комбінації фільтрів) — старі записи просто
    /// більше не читаються й зникають за TTL.
    /// </summary>
    Task<string> GetVersionAsync(string versionKey, CancellationToken cancellationToken);

    /// <summary>Нова версія сімейства — масова інвалідація.</summary>
    Task BumpVersionAsync(string versionKey, string reason, CancellationToken cancellationToken);
}

/// <summary>
/// Реакція сервісу на інвалідацію, яку опублікував ІНШИЙ екземпляр або сервіс (Redis pub/sub). Наприклад, Aggregator
/// прибирає агреговану картку, коли recruitment-api повідомив про зміну заявки.
/// </summary>
public interface ICacheInvalidationListener
{
    Task OnInvalidatedAsync(IReadOnlyCollection<string> keys, string reason, CancellationToken cancellationToken);
}

public static class TwoLevelCacheExtensions
{
    public static Task InvalidateAsync(this ITwoLevelCache cache, string key, string reason,
        CancellationToken cancellationToken) =>
        cache.InvalidateAsync([key], reason, cancellationToken);
}
