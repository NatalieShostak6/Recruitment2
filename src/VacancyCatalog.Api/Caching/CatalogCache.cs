using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Recruitment.ServiceDefaults.Caching;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Api.Caching;

/// <summary>
/// Схема ключів і політики кешу Vacancy Catalog. Префікс <c>catalog:</c> відокремлює дані сервісу в спільному Redis;
/// за ключем видно, що лежить у записі (<c>catalog:vacancy:42</c>), — його легко знайти в redis-cli та інвалідувати.
/// <para>Чому кешується саме каталог: картки вакансій і довідник навичок читають усі (стрічка, Aggregator, Hiring при
/// поданні заявки), а змінює їх лише рекрутер кількох вакансій — читань на порядки більше, ніж записів.</para>
/// </summary>
public static class CatalogCache
{
    /// <summary>Картка вакансії: читається найчастіше, змінюється рідко.</summary>
    public static string Vacancy(long id) => $"catalog:vacancy:{id}";

    /// <summary>Версія сімейства «сторінки стрічки вакансій»: будь-яка зміна вакансії робить усі сторінки застарілими.</summary>
    public const string VacancyListVersion = "catalog:vacancies:version";

    /// <summary>
    /// Сторінка стрічки: версія + хеш УСІХ параметрів запиту (фільтри, сортування, сторінка). Комбінацій фільтрів
    /// необмежено багато — перелічити їх для інвалідації неможливо, тому інвалідується версія.
    /// </summary>
    public static string VacancyList(string version, VacancyQuery query) => $"catalog:vacancies:{version}:{Hash(query)}";

    /// <summary>Довідник навичок: <c>catalog:skills:all</c> або <c>catalog:skills:technical</c>.</summary>
    public static string Skills(SkillCategory? category) =>
        $"catalog:skills:{category?.ToString().ToLowerInvariant() ?? "all"}";

    public static string Skill(long id) => $"catalog:skill:{id}";

    /// <summary>
    /// Картка: L1 5 хв absolute + 1 хв sliding (популярна вакансія тримається в пам'яті, поки її читають, але не довше
    /// 5 хв), L2 — 30 хв. Зміна вакансії інвалідує ключ одразу, TTL — лише страховка.
    /// </summary>
    public static readonly CacheEntryPolicy VacancyPolicy =
        new("vacancy", l1Ttl: TimeSpan.FromMinutes(5), l2Ttl: TimeSpan.FromMinutes(30), l1Sliding: TimeSpan.FromMinutes(1));

    /// <summary>Сторінки стрічки: багато різних ключів, кожен потрібен недовго — короткі TTL.</summary>
    public static readonly CacheEntryPolicy VacancyListPolicy =
        new("vacancy-list", l1Ttl: TimeSpan.FromSeconds(30), l2Ttl: TimeSpan.FromMinutes(2));

    /// <summary>Довідник: змінюється найрідше (лише додавання навичок), High — витісняється з пам'яті останнім.</summary>
    public static readonly CacheEntryPolicy SkillsPolicy =
        new("skills", l1Ttl: TimeSpan.FromMinutes(10), l2Ttl: TimeSpan.FromHours(1), priority: CacheItemPriority.High);

    private static string Hash(VacancyQuery query)
    {
        // Канонічний рядок (інваріантна культура, ефективний розмір сторінки): однакові запити → однаковий ключ.
        var canonical = string.Join('|',
            query.Search?.Trim(), query.CompanyId, query.Seniority, query.WorkMode, query.EmploymentType,
            query.City?.Trim(), query.Skill?.Trim(), Format(query.MinSalary), Format(query.MaxSalary), query.Currency,
            query.IsOpen, query.SortBy.ToLowerInvariant(), query.IsDescending ? "desc" : "asc", Math.Max(query.Page, 1),
            query.EffectivePageSize);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))[..16];
    }

    private static string? Format(decimal? value) => value?.ToString(CultureInfo.InvariantCulture);
}
