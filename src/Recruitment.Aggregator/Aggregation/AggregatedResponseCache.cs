using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Recruitment.ServiceDefaults.Caching;

namespace Recruitment.Aggregator.Aggregation;

/// <summary>Кеш зібраних відповідей (розділ <c>Aggregator:ResponseCache</c>).</summary>
public sealed class AggregatedCacheOptions
{
    public const string SectionName = "Aggregator:ResponseCache";

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 30–60 с: агрегат залежить від трьох сервісів, а події змін надходять не про все (кандидат, резюме) — короткий
    /// TTL обмежує застарілість, але повторні відкриття картки за хвилину не будять три сервіси.
    /// </summary>
    public TimeSpan Ttl { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>Схема ключів Aggregator: префікс <c>aggregator:</c> у спільному Redis.</summary>
public static class AggregatorCacheKeys
{
    public static string Card(long applicationId) => $"aggregator:application:{applicationId}:card";

    public static string Pipeline(long vacancyId) => $"aggregator:vacancy:{vacancyId}:pipeline";

    /// <summary>
    /// Версія даних вакансії для карток: картка зберігається за id ЗАЯВКИ, а вакансію в ній змінює каталог — подія
    /// <c>catalog:vacancy:{id}</c> не знає, які картки її містять. Тож картка пам'ятає версію вакансії, з якою її
    /// зібрано, подія каталогу змінює версію, і картка з іншою версією вважається застарілою.
    /// </summary>
    public static string VacancyVersion(long vacancyId) => $"aggregator:vacancy:{vacancyId}:version";
}

/// <summary>Запис картки в кеші: сама картка + версія вакансії на момент збирання.</summary>
public sealed record CachedApplicationCard(ApplicationCardDto Card, long? VacancyId, string? VacancyVersion);

/// <summary>
/// Кеш агрегованих відповідей у Redis поверх <see cref="RecruitmentAggregator"/>.
/// <list type="bullet">
/// <item>лише L2 (<see cref="CacheEntryPolicy.DistributedOnly"/>): одна копія на всі екземпляри Aggregator, інвалідація —
/// одне видалення в Redis;</item>
/// <item><b>часткова відповідь не кешується</b> (хоч одне джерело unavailable): інакше збій сервісу «застиг» би в кеші
/// на весь TTL і після його відновлення;</item>
/// <item><c>Cache-Control: no-cache</c> від клієнта — зібрати заново (і оновити кеш), X-Cache: BYPASS;</item>
/// <item>результат — у заголовку <c>X-Cache</c> (<c>aggregator-card=HIT-L2</c> / <c>MISS</c> / <c>STALE</c> / <c>BYPASS</c>),
/// звідки прийшли дані кожного джерела — у <c>sources[].cache</c>.</item>
/// </list>
/// </summary>
public sealed class CachedRecruitmentAggregator(
    RecruitmentAggregator aggregator,
    ITwoLevelCache cache,
    CacheOutcomeTracker tracker,
    IOptions<AggregatedCacheOptions> options,
    ILogger<CachedRecruitmentAggregator> logger)
{
    public const string CardEntry = "aggregator-card";
    public const string PipelineEntry = "aggregator-pipeline";

    private readonly AggregatedCacheOptions _options = options.Value;
    private CacheEntryPolicy CardPolicy => CacheEntryPolicy.DistributedOnly(CardEntry, _options.Ttl);
    private CacheEntryPolicy PipelinePolicy => CacheEntryPolicy.DistributedOnly(PipelineEntry, _options.Ttl);

    public static bool IsComplete(IEnumerable<SourceStatusDto> sources) => sources.All(s => s.Status != "unavailable");

    public async Task<ApplicationCardDto?> GetApplicationCardAsync(long applicationId, bool bypassCache,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return await aggregator.GetApplicationCardAsync(applicationId, cancellationToken);
        }

        var key = AggregatorCacheKeys.Card(applicationId);
        if (bypassCache)
        {
            tracker.Record(CardEntry, "BYPASS");
            return await RefreshCardAsync(key, applicationId, cancellationToken);
        }

        var cached = await cache.GetOrCreateAsync(key, ct => BuildCardAsync(applicationId, ct), CardPolicy,
            cancellationToken, cacheIf: entry => IsComplete(entry.Card.Sources));
        if (cached is null)
        {
            return null;
        }

        if (cached.VacancyId is { } vacancyId
            && await cache.GetVersionAsync(AggregatorCacheKeys.VacancyVersion(vacancyId), cancellationToken) != cached.VacancyVersion)
        {
            // Каталог змінив вакансію після того, як картку зібрали (див. AggregatorCacheKeys.VacancyVersion).
            tracker.Record(CardEntry, "STALE");
            logger.LogInformation("Cached application card {ApplicationId} is stale: vacancy {VacancyId} changed", applicationId,
                vacancyId);
            return await RefreshCardAsync(key, applicationId, cancellationToken);
        }

        return cached.Card;
    }

    public async Task<VacancyPipelineDto?> GetVacancyPipelineAsync(long vacancyId, bool bypassCache,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return await aggregator.GetVacancyPipelineAsync(vacancyId, cancellationToken);
        }

        var key = AggregatorCacheKeys.Pipeline(vacancyId);
        if (!bypassCache)
        {
            return await cache.GetOrCreateAsync(key, ct => aggregator.GetVacancyPipelineAsync(vacancyId, ct),
                PipelinePolicy, cancellationToken, cacheIf: pipeline => IsComplete(pipeline.Sources));
        }

        tracker.Record(PipelineEntry, "BYPASS");
        var fresh = await aggregator.GetVacancyPipelineAsync(vacancyId, cancellationToken);
        if (fresh is not null && IsComplete(fresh.Sources))
        {
            await cache.SetAsync(key, fresh, PipelinePolicy, cancellationToken);
        }

        return fresh;
    }

    private async Task<CachedApplicationCard?> BuildCardAsync(long applicationId, CancellationToken cancellationToken)
    {
        var card = await aggregator.GetApplicationCardAsync(applicationId, cancellationToken);
        if (card is null)
        {
            return null;
        }

        var vacancyId = card.Vacancy?.Id;
        var version = vacancyId is { } id
            ? await cache.GetVersionAsync(AggregatorCacheKeys.VacancyVersion(id), cancellationToken)
            : null;
        return new CachedApplicationCard(card, vacancyId, version);
    }

    private async Task<ApplicationCardDto?> RefreshCardAsync(string key, long applicationId,
        CancellationToken cancellationToken)
    {
        var fresh = await BuildCardAsync(applicationId, cancellationToken);
        if (fresh is null)
        {
            await cache.InvalidateAsync(key, "application not found", cancellationToken);
            return null;
        }

        if (IsComplete(fresh.Card.Sources))
        {
            await cache.SetAsync(key, fresh, CardPolicy, cancellationToken);
        }

        return fresh.Card;
    }
}

/// <summary>
/// Подієва інвалідація агрегатів: сервіси публікують у Redis pub/sub ключі, дані за якими змінилися, — Aggregator
/// прибирає зібрані з них відповіді, не чекаючи TTL.
/// <list type="table">
/// <item><term>hiring:application:{id}</term><description>картка заявки {id}</description></item>
/// <item><term>hiring:vacancy:{id}:applications</term><description>воронка вакансії {id}</description></item>
/// <item><term>talent:application:{id}:interviews</term><description>картка заявки {id}</description></item>
/// <item><term>talent:vacancy:{id}:interviews</term><description>воронка вакансії {id}</description></item>
/// <item><term>catalog:vacancy:{id}</term><description>воронка {id} і нова версія вакансії для карток</description></item>
/// </list>
/// Без подій (кандидат, резюме) агрегат оновиться за TTL.
/// </summary>
public sealed partial class AggregatedResponseInvalidation(ITwoLevelCache cache, ILogger<AggregatedResponseInvalidation> logger)
    : ICacheInvalidationListener
{
    public async Task OnInvalidatedAsync(IReadOnlyCollection<string> keys, string reason, CancellationToken cancellationToken)
    {
        var drop = new HashSet<string>();
        var vacancyVersions = new HashSet<string>();
        foreach (var key in keys)
        {
            if (Map(key) is not var (kind, id))
            {
                continue;
            }

            switch (kind)
            {
                case "hiring:application" or "talent:application":
                    drop.Add(AggregatorCacheKeys.Card(id));
                    break;
                case "hiring:vacancy" or "talent:vacancy":
                    drop.Add(AggregatorCacheKeys.Pipeline(id));
                    break;
                case "catalog:vacancy":
                    drop.Add(AggregatorCacheKeys.Pipeline(id));
                    vacancyVersions.Add(AggregatorCacheKeys.VacancyVersion(id));
                    break;
            }
        }

        if (drop.Count == 0 && vacancyVersions.Count == 0)
        {
            return;
        }

        logger.LogInformation("Upstream change ({Reason}): dropping aggregated responses {CacheKeys}", reason,
            drop.Concat(vacancyVersions));
        await cache.InvalidateAsync(drop, $"upstream: {reason}", cancellationToken);
        foreach (var versionKey in vacancyVersions)
        {
            await cache.BumpVersionAsync(versionKey, $"upstream: {reason}", cancellationToken);
        }
    }

    internal static (string Kind, long Id)? Map(string key)
    {
        var match = UpstreamKey().Match(key);
        return match.Success && long.TryParse(match.Groups["id"].ValueSpan, out var id)
            ? ($"{match.Groups["service"].Value}:{match.Groups["entity"].Value}", id)
            : null;
    }

    // hiring:application:7 · hiring:vacancy:3:applications · talent:application:7:interviews ·
    // talent:vacancy:3:interviews · catalog:vacancy:3 (але не catalog:vacancies:… — списки агрегатор не кешує)
    [GeneratedRegex(
        @"^(?<service>hiring|talent|catalog):(?<entity>application|vacancy):(?<id>\d+)(?::(?:applications|interviews))?$",
        RegexOptions.CultureInvariant)]
    private static partial Regex UpstreamKey();
}
