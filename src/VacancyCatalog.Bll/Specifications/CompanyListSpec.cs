using Ardalis.Specification;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Bll.Specifications;

/// <summary>
/// ДРУГА специфікація з іншими критеріями — працює через той самий WithSpecification() у
/// GenericRepository без жодних змін у репозиторії. Додатково показує проєкцію (Select) у DTO:
/// кількість відкритих вакансій рахує SQL (підзапит COUNT), а не C#.
/// </summary>
public sealed class CompanyListSpec : Specification<Company, CompanyListItemDto>
{
    public CompanyListSpec(CompanyQuery q)
    {
        Query.AsNoTracking();

        var search = q.Search?.Trim();
        Query.Where(c => c.Name.Contains(search!), !string.IsNullOrEmpty(search));
        Query.Where(c => c.Industry == q.Industry, !string.IsNullOrWhiteSpace(q.Industry));
        Query.Where(c => c.Vacancies.Any(v => v.IsOpen) == q.HasOpenVacancies, q.HasOpenVacancies is not null);

        switch (q.SortBy.ToLowerInvariant(), q.IsDescending)
        {
            case ("createdat", true): Query.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id); break;
            case ("createdat", false): Query.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id); break;
            case ("openvacancies", true): Query.OrderByDescending(c => c.Vacancies.Count(v => v.IsOpen)).ThenBy(c => c.Id); break;
            case ("openvacancies", false): Query.OrderBy(c => c.Vacancies.Count(v => v.IsOpen)).ThenBy(c => c.Id); break;
            case (_, true): Query.OrderByDescending(c => c.Name).ThenBy(c => c.Id); break;
            default: Query.OrderBy(c => c.Name).ThenBy(c => c.Id); break;
        }

        Query.Skip(q.Skip).Take(q.EffectivePageSize);

        Query.Select(c => new CompanyListItemDto
        {
            Id = c.Id,
            Name = c.Name,
            Slug = c.Slug,
            Industry = c.Industry,
            OpenVacancies = c.Vacancies.Count(v => v.IsOpen)
        });
    }
}

/// <summary>Довідник навичок, опційно за категорією, за алфавітом.</summary>
public sealed class SkillsSpec : Specification<Skill>
{
    public SkillsSpec(SkillCategory? category)
    {
        Query.AsNoTracking()
            .Where(s => s.Category == category, category is not null)
            .OrderBy(s => s.Name);
    }
}

/// <summary>Навички з переданого набору Id — для перевірки, що всі існують, одним запитом.</summary>
public sealed class SkillsByIdsSpec : Specification<Skill>
{
    public SkillsByIdsSpec(IReadOnlyCollection<long> ids) =>
        Query.AsNoTracking().Where(s => ids.Contains(s.Id));
}

/// <summary>Навичка за назвою (перевірка унікальності перед створенням).</summary>
public sealed class SkillByNameSpec : Specification<Skill>
{
    public SkillByNameSpec(string name) =>
        Query.AsNoTracking().Where(s => s.Name == name);
}
