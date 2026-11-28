using Microsoft.EntityFrameworkCore;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.ReadModels;

namespace VacancyCatalog.Dal.Repositories;

/// <summary>LINQ to Entities: вибірка «багато до багатьох» через проміжну сутність і її власні поля.</summary>
public sealed class VacancySkillRepository(CatalogDbContext context)
    : GenericRepository<VacancySkill>(context), IVacancySkillRepository
{
    public async Task<IReadOnlyList<VacancySkillMatch>> FindVacanciesBySkillAsync(long skillId,
        SkillLevel? minLevel, bool mandatoryOnly, bool openOnly, DateTime? addedSince,
        CancellationToken cancellationToken = default)
    {
        IQueryable<VacancySkill> query = Set.AsNoTracking()
            .TagWith("LINQ M:N: vacancies by skill")
            .Where(vs => vs.SkillId == skillId);

        if (minLevel is not null)
        {
            // Рівень зберігається рядком, тож «>=» у SQL порівнював би алфавітно.
            // Тому обчислюємо множину допустимих рівнів у C# і передаємо як IN (...).
            var levels = Enum.GetValues<SkillLevel>().Where(l => l >= minLevel).ToList();
            query = query.Where(vs => levels.Contains(vs.RequiredLevel));
        }

        if (mandatoryOnly)
        {
            query = query.Where(vs => vs.IsMandatory);
        }

        if (openOnly)
        {
            query = query.Where(vs => vs.Vacancy.IsOpen);
        }

        if (addedSince is not null)
        {
            query = query.Where(vs => vs.AddedAt >= addedSince);
        }

        return await query
            .OrderByDescending(vs => vs.IsMandatory)
            .ThenByDescending(vs => vs.AddedAt)
            .ThenBy(vs => vs.VacancyId)
            .Select(vs => new VacancySkillMatch(
                vs.VacancyId,
                vs.Vacancy.Title,
                vs.Vacancy.Company.Name,
                vs.Vacancy.SeniorityLevel,
                vs.Vacancy.IsOpen,
                vs.Skill.Name,
                vs.RequiredLevel,
                vs.IsMandatory,
                vs.AddedAt))
            .ToListAsync(cancellationToken);
    }
}
