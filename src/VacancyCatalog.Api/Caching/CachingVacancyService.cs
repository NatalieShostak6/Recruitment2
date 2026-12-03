using Recruitment.ServiceDefaults.Caching;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;
using static VacancyCatalog.Api.Caching.CatalogCacheInvalidation;

namespace VacancyCatalog.Api.Caching;

/// <summary>
/// Декоратор <see cref="IVacancyService"/> (cache-aside): читання — L1 → Redis → база, запис — база, потім
/// інвалідація картки й версії стрічки. Ні BLL, ні контролери, ні gRPC-сервіс про кеш не знають.
/// </summary>
public sealed class CachingVacancyService(IVacancyService inner, ITwoLevelCache cache) : IVacancyService
{
    public async Task<PagedResult<VacancyListItemDto>> GetListAsync(VacancyQuery query,
        CancellationToken cancellationToken)
    {
        var version = await cache.GetVersionAsync(CatalogCache.VacancyListVersion, cancellationToken);
        return (await cache.GetOrCreateAsync(CatalogCache.VacancyList(version, query),
            async token => await inner.GetListAsync(query, token), CatalogCache.VacancyListPolicy, cancellationToken))!;
    }

    /// <summary>Неіснуюча вакансія — виняток з BLL (404), він не кешується.</summary>
    public async Task<VacancyDetailsDto> GetByIdAsync(long id, CancellationToken cancellationToken) =>
        (await cache.GetOrCreateAsync(CatalogCache.Vacancy(id),
            async token => await inner.GetByIdAsync(id, token), CatalogCache.VacancyPolicy, cancellationToken))!;

    public Task<VacancyDetailsDto> CreateAsync(CreateVacancyDto input, CancellationToken cancellationToken) =>
        // Нової картки в кеші ще немає — застаріли лише сторінки стрічки.
        WriteAsync(() => inner.CreateAsync(input, cancellationToken),
            () => cache.BumpVersionAsync(CatalogCache.VacancyListVersion, "VacancyCreated", CancellationToken.None));

    public Task<VacancyDetailsDto> UpdateAsync(long id, UpdateVacancyDto input, CancellationToken cancellationToken) =>
        WriteAsync(() => inner.UpdateAsync(id, input, cancellationToken), Changed(id, "VacancyUpdated"));

    public Task<VacancyDetailsDto> ChangeSalaryAsync(long id, ChangeSalaryDto input,
        CancellationToken cancellationToken) =>
        WriteAsync(() => inner.ChangeSalaryAsync(id, input, cancellationToken), Changed(id, "VacancySalaryChanged"));

    public Task PublishAsync(long id, CancellationToken cancellationToken) =>
        WriteAsync(() => inner.PublishAsync(id, cancellationToken), Changed(id, "VacancyPublished"));

    public Task CloseAsync(long id, CancellationToken cancellationToken) =>
        WriteAsync(() => inner.CloseAsync(id, cancellationToken), Changed(id, "VacancyClosed"));

    public Task AddSkillAsync(long id, AddVacancySkillDto input, CancellationToken cancellationToken) =>
        WriteAsync(() => inner.AddSkillAsync(id, input, cancellationToken), Changed(id, "VacancySkillAdded"));

    public Task RemoveSkillAsync(long id, long skillId, CancellationToken cancellationToken) =>
        WriteAsync(() => inner.RemoveSkillAsync(id, skillId, cancellationToken), Changed(id, "VacancySkillRemoved"));

    public Task DeleteAsync(long id, CancellationToken cancellationToken) =>
        WriteAsync(() => inner.DeleteAsync(id, cancellationToken), Changed(id, "VacancyDeleted"));

    private Func<Task> Changed(long id, string reason) => () => cache.VacanciesChangedAsync([id], reason);
}
