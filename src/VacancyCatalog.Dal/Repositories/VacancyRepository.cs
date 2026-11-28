using Microsoft.EntityFrameworkCore;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal.Repositories;

/// <summary>EAGER LOADING: пов'язані дані завантажуються одним запитом разом з основною сутністю.</summary>
public sealed class VacancyRepository(CatalogDbContext context)
    : GenericRepository<Vacancy>(context), IVacancyRepository
{
    public Task<Vacancy?> GetWithDetailsAsync(long id, CancellationToken cancellationToken = default) =>
        Set.TagWith("Eager loading: vacancy card")
            .Include(v => v.Company).ThenInclude(c => c.Profile)  // N:1 → 1:1
            .Include(v => v.Department)                           // N:1 (необов'язковий)
            .Include(v => v.Skills).ThenInclude(vs => vs.Skill)   // M:N через проміжну сутність
            .FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public Task<bool> ExistsBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
        Set.AnyAsync(v => v.Slug == slug, cancellationToken);
}
