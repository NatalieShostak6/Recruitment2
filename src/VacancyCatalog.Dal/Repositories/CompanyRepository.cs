using Microsoft.EntityFrameworkCore;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal.Repositories;

/// <summary>
/// EXPLICIT LOADING: основна сутність завантажується окремо, а пов'язані дані — окремим запитом
/// через <c>Context.Entry(...).Collection(...).LoadAsync()</c> лише тоді, коли вони справді потрібні.
/// </summary>
public sealed class CompanyRepository(CatalogDbContext context)
    : GenericRepository<Company>(context), ICompanyRepository
{
    public async Task<Company?> GetWithVacanciesAsync(long id, bool includeVacancies,
        CancellationToken cancellationToken = default)
    {
        // 1-й запит: компанія + профіль (1:1) + відділи — JOIN-и в межах одного запиту.
        var company = await Set.TagWith("Explicit loading #1: company")
            .Include(c => c.Profile)
            .Include(c => c.Departments)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (company is null || !includeVacancies)
        {
            return company;
        }

        // 2-й запит: вакансії компанії (з відділом) — лише за потреби.
        await Context.Entry(company)
            .Collection(c => c.Vacancies)
            .Query()
            .TagWith("Explicit loading #2: company vacancies")
            .Include(v => v.Department)
            .LoadAsync(cancellationToken);

        return company;
    }

    public async Task<Company?> GetForDeletionAsync(long id, CancellationToken cancellationToken = default)
    {
        var company = await Set.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (company is null)
        {
            return null;
        }

        await Context.Entry(company).Collection(c => c.Vacancies).LoadAsync(cancellationToken);
        await Context.Entry(company).Collection(c => c.Departments).LoadAsync(cancellationToken);
        return company;
    }

    public Task<bool> ExistsBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
        Set.AnyAsync(c => c.Slug == slug, cancellationToken);

    public Task<bool> HasDepartmentAsync(long companyId, long departmentId,
        CancellationToken cancellationToken = default) =>
        Context.Departments.AnyAsync(d => d.Id == departmentId && d.CompanyId == companyId, cancellationToken);
}
