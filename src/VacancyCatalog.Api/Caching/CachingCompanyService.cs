using Recruitment.ServiceDefaults.Caching;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;
using static VacancyCatalog.Api.Caching.CatalogCacheInvalidation;

namespace VacancyCatalog.Api.Caching;

/// <summary>
/// Компанії самі не кешуються, але їх видалення змінює кешовані дані: разом з компанією м'яко видаляються її вакансії
/// (їх картки в кеші стали б «привидами») і змінюється стрічка.
/// </summary>
public sealed class CachingCompanyService(ICompanyService inner, ITwoLevelCache cache) : ICompanyService
{
    public Task<PagedResult<CompanyListItemDto>> GetListAsync(CompanyQuery query, CancellationToken cancellationToken) =>
        inner.GetListAsync(query, cancellationToken);

    public Task<CompanyDetailsDto> GetByIdAsync(long id, bool includeVacancies, CancellationToken cancellationToken) =>
        inner.GetByIdAsync(id, includeVacancies, cancellationToken);

    public Task<CompanyDetailsDto> CreateAsync(CreateCompanyDto input, CancellationToken cancellationToken) =>
        inner.CreateAsync(input, cancellationToken); // вакансій у нової компанії ще немає

    public async Task DeleteAsync(long id, CancellationToken cancellationToken)
    {
        // Які вакансії зникнуть — дізнаємось до видалення (після нього компанія вже «не існує»).
        var company = await inner.GetByIdAsync(id, includeVacancies: true, cancellationToken);
        var vacancyIds = company.Vacancies?.Select(v => v.Id).ToList() ?? [];

        await WriteAsync(() => inner.DeleteAsync(id, cancellationToken),
            () => cache.VacanciesChangedAsync(vacancyIds, "CompanyDeleted"));
    }
}
