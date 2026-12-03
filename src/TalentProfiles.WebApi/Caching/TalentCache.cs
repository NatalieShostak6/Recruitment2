using Recruitment.ServiceDefaults.Caching;

namespace TalentProfiles.WebApi.Caching;

/// <summary>
/// Ключі й політики кешу Talent Profiles. Кешуються дані, які часто читає Aggregator і які дорого рахувати:
/// <list type="bullet">
/// <item>статистика співбесід по вакансіях — aggregation pipeline ($group) по всій колекції нотаток, потрібна кожній
/// «воронці вакансії»;</item>
/// <item>нотатки співбесід заявки — кеш на рівні gRPC-сервісу (картка заявки в Aggregator).</item>
/// </list>
/// Резюме не кешуються: це персональні дані кандидата (email, телефон) — копії в спільному Redis їм ні до чого.
/// </summary>
public static class TalentCache
{
    public const string InterviewStats = "talent:interview-stats";

    public static string ApplicationInterviews(long applicationId) => $"talent:application:{applicationId}:interviews";

    /// <summary>
    /// Подія для інших сервісів (сам Talent цей ключ не кешує): змінилися співбесіди вакансії — Aggregator прибирає
    /// кешовану воронку саме цієї вакансії, а не всіх.
    /// </summary>
    public static string VacancyInterviews(long vacancyId) => $"talent:vacancy:{vacancyId}:interviews";

    public static readonly CacheEntryPolicy InterviewStatsPolicy =
        new("interview-stats", l1Ttl: TimeSpan.FromSeconds(30), l2Ttl: TimeSpan.FromMinutes(5));

    public static readonly CacheEntryPolicy ApplicationInterviewsPolicy =
        new("application-interviews", l1Ttl: TimeSpan.FromSeconds(30), l2Ttl: TimeSpan.FromMinutes(5));
}
