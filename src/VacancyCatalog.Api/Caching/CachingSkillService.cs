using Recruitment.ServiceDefaults.Caching;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;
using VacancyCatalog.Domain.Entities;
using static VacancyCatalog.Api.Caching.CatalogCacheInvalidation;

namespace VacancyCatalog.Api.Caching;

/// <summary>
/// Довідник навичок — класичний кандидат на кеш: читають при кожному створенні вакансії й у фільтрах, а змінюється
/// він лише додаванням нової навички. Вибірка «вакансії з навичкою» не кешується: вона залежить від вакансій.
/// </summary>
public sealed class CachingSkillService(ISkillService inner, ITwoLevelCache cache) : ISkillService
{
    public async Task<IReadOnlyList<SkillDto>> GetAllAsync(SkillCategory? category,
        CancellationToken cancellationToken) =>
        (await cache.GetOrCreateAsync(CatalogCache.Skills(category),
            async token => await inner.GetAllAsync(category, token), CatalogCache.SkillsPolicy, cancellationToken))!;

    public async Task<SkillDto> GetByIdAsync(long id, CancellationToken cancellationToken) =>
        (await cache.GetOrCreateAsync(CatalogCache.Skill(id),
            async token => await inner.GetByIdAsync(id, token), CatalogCache.SkillsPolicy, cancellationToken))!;

    public Task<SkillDto> CreateAsync(CreateSkillDto input, CancellationToken cancellationToken) =>
        // Нова навичка з'являється у списку всіх і у списку своєї категорії.
        WriteAsync(() => inner.CreateAsync(input, cancellationToken),
            () => cache.InvalidateAsync([CatalogCache.Skills(null), CatalogCache.Skills(input.Category)],
                "SkillCreated", CancellationToken.None));

    public Task<IReadOnlyList<VacancySkillMatchDto>> GetVacanciesAsync(long skillId, SkillVacanciesQuery query,
        CancellationToken cancellationToken) =>
        inner.GetVacanciesAsync(skillId, query, cancellationToken);
}
