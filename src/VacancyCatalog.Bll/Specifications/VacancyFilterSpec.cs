using System.Linq.Expressions;
using Ardalis.Specification;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Bll.Specifications;

/// <summary>
/// Критерії вибірки стрічки вакансій: Where + Include + OrderBy + Skip/Take. Специфікація не залежить
/// від EF Core (лише Ardalis.Specification), тож її можна перевірити в пам'яті (spec.Evaluate(list)).
/// Репозиторій застосовує її через WithSpecification() — і EF перетворює все на ОДИН SQL-запит
/// з WHERE ... ORDER BY ... OFFSET/FETCH. Для підрахунку totalCount той самий об'єкт
/// застосовується лише з критеріями (без сортування й пагінації).
/// </summary>
public sealed class VacancyFilterSpec : Specification<Vacancy>
{
    public VacancyFilterSpec(VacancyQuery q)
    {
        Query.AsNoTracking()
            .Include(v => v.Company)
            .Include(v => v.Department);

        var search = q.Search?.Trim();
        Query.Where(v => v.Title.Contains(search!) || v.Company.Name.Contains(search!),
            !string.IsNullOrEmpty(search));

        Query.Where(v => v.CompanyId == q.CompanyId, q.CompanyId is not null);
        Query.Where(v => v.SeniorityLevel == q.Seniority, q.Seniority is not null);
        Query.Where(v => v.WorkMode == q.WorkMode, q.WorkMode is not null);
        Query.Where(v => v.EmploymentType == q.EmploymentType, q.EmploymentType is not null);
        Query.Where(v => v.City == q.City, !string.IsNullOrWhiteSpace(q.City));
        Query.Where(v => v.Currency == q.Currency, q.Currency is not null);
        Query.Where(v => v.IsOpen == q.IsOpen, q.IsOpen is not null);
        Query.Where(v => v.SalaryMax >= q.MinSalary, q.MinSalary is not null);
        Query.Where(v => v.SalaryMin <= q.MaxSalary, q.MaxSalary is not null);

        // Фільтр через M:N: EXISTS (SELECT ... FROM VacancySkills JOIN Skills ...).
        var skill = q.Skill?.Trim();
        Query.Where(v => v.Skills.Any(vs => vs.Skill.Name == skill), !string.IsNullOrEmpty(skill));

        // Лише дозволені поля сортування (валідатор відхиляє інші з 400).
        // ThenBy(Id) — стабільний порядок, інакше рядки з однаковим ключем «стрибали б» між сторінками.
        Expression<Func<Vacancy, object?>> key = q.SortBy.ToLowerInvariant() switch
        {
            "title" => v => v.Title,
            "salary" => v => v.SalaryMax,
            "createdat" => v => v.CreatedAt,
            _ => v => v.PublishedAt
        };

        if (q.IsDescending)
        {
            Query.OrderByDescending(key).ThenByDescending(v => v.Id);
        }
        else
        {
            Query.OrderBy(key).ThenBy(v => v.Id);
        }

        Query.Skip(q.Skip).Take(q.EffectivePageSize);
    }
}
