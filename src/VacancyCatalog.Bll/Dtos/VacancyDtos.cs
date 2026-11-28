using System.ComponentModel.DataAnnotations;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Bll.Dtos;

// Поділ валідації: ПРОСТІ правила (обов'язковість, довжина, діапазон) — DataAnnotations тут, на DTO;
// СКЛАДНІ (формат slug, зарплатна вилка, допустимі значення enum, унікальність у списку) — FluentValidation
// в окремих класах (Validation/). Одне правило описано лише в одному місці.

/// <summary>Вакансія в списку (стрічці).</summary>
public sealed class VacancyListItemDto
{
    public long Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public long CompanyId { get; init; }
    public string CompanyName { get; init; } = string.Empty;
    public string? DepartmentName { get; init; }
    public SeniorityLevel SeniorityLevel { get; init; }
    public EmploymentType EmploymentType { get; init; }
    public WorkMode WorkMode { get; init; }
    public string? City { get; init; }
    public decimal? SalaryMin { get; init; }
    public decimal? SalaryMax { get; init; }
    public Currency Currency { get; init; }
    public bool IsOpen { get; init; }
    public DateTime? PublishedAt { get; init; }
}

/// <summary>Картка вакансії з компанією, відділом і навичками.</summary>
public sealed class VacancyDetailsDto
{
    public long Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public string? Description { get; init; }
    public CompanySummaryDto Company { get; init; } = null!;
    public DepartmentDto? Department { get; init; }
    public SeniorityLevel SeniorityLevel { get; init; }
    public EmploymentType EmploymentType { get; init; }
    public WorkMode WorkMode { get; init; }
    public string? City { get; init; }
    public decimal? SalaryMin { get; init; }
    public decimal? SalaryMax { get; init; }
    public Currency Currency { get; init; }
    public bool IsOpen { get; init; }
    public DateTime? PublishedAt { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
    public IReadOnlyList<VacancySkillDto> Skills { get; init; } = [];
}

/// <summary>Вимога вакансії до навички (рядок проміжної таблиці VacancySkills).</summary>
public sealed class VacancySkillDto
{
    public long SkillId { get; init; }
    public string SkillName { get; init; } = string.Empty;
    public SkillCategory SkillCategory { get; init; }
    public SkillLevel RequiredLevel { get; init; }
    public bool IsMandatory { get; init; }
    public DateTime AddedAt { get; init; }
}

/// <summary>Створення вакансії (чернетки). Опублікувати — окремою дією POST /publish.</summary>
public sealed class CreateVacancyDto
{
    [Range(1, long.MaxValue)]
    public long CompanyId { get; init; }

    /// <summary>Відділ тієї самої компанії (необов'язково).</summary>
    public long? DepartmentId { get; init; }

    [Required, StringLength(Vacancy.TitleMaxLength, MinimumLength = 3)]
    public string Title { get; init; } = string.Empty;

    /// <summary>Частина URL: малі латинські літери, цифри, дефіс. Унікальний — дубль → 409.</summary>
    [Required, StringLength(Vacancy.SlugMaxLength, MinimumLength = 3)]
    public string Slug { get; init; } = string.Empty;

    [StringLength(8000)]
    public string? Description { get; init; }

    public SeniorityLevel SeniorityLevel { get; init; } = SeniorityLevel.Middle;
    public EmploymentType EmploymentType { get; init; } = EmploymentType.FullTime;
    public WorkMode WorkMode { get; init; } = WorkMode.Hybrid;

    [StringLength(Vacancy.CityMaxLength)]
    public string? City { get; init; }

    public decimal? SalaryMin { get; init; }
    public decimal? SalaryMax { get; init; }
    public Currency Currency { get; init; } = Currency.USD;

    /// <summary>Навички, які вимагає вакансія (можна додати й пізніше).</summary>
    public List<AddVacancySkillDto> Skills { get; init; } = [];
}

public sealed class UpdateVacancyDto
{
    public long? DepartmentId { get; init; }

    [Required, StringLength(Vacancy.TitleMaxLength, MinimumLength = 3)]
    public string Title { get; init; } = string.Empty;

    [StringLength(8000)]
    public string? Description { get; init; }

    public SeniorityLevel SeniorityLevel { get; init; }
    public EmploymentType EmploymentType { get; init; }
    public WorkMode WorkMode { get; init; }

    [StringLength(Vacancy.CityMaxLength)]
    public string? City { get; init; }
}

/// <summary>Зміна зарплатної вилки (бізнес-операція сутності Vacancy.ChangeSalary).</summary>
public sealed class ChangeSalaryDto
{
    public decimal? SalaryMin { get; init; }
    public decimal? SalaryMax { get; init; }
    public Currency Currency { get; init; } = Currency.USD;
}

public sealed class AddVacancySkillDto
{
    [Range(1, long.MaxValue)]
    public long SkillId { get; init; }

    public SkillLevel RequiredLevel { get; init; } = SkillLevel.Intermediate;

    public bool IsMandatory { get; init; } = true;
}

/// <summary>
/// Параметри GET /api/vacancies. Фільтрація, сортування й пагінація виконуються в SQL
/// (специфікація VacancyFilterSpec), а не в пам'яті.
/// </summary>
public sealed class VacancyQuery : PageQuery
{
    public static readonly string[] SortFields = ["publishedAt", "title", "salary", "createdAt"];

    /// <summary>Пошук у назві вакансії або назві компанії.</summary>
    public string? Search { get; init; }

    public long? CompanyId { get; init; }
    public SeniorityLevel? Seniority { get; init; }
    public WorkMode? WorkMode { get; init; }
    public EmploymentType? EmploymentType { get; init; }
    public string? City { get; init; }

    /// <summary>Назва навички (M:N): вакансії, що її вимагають.</summary>
    public string? Skill { get; init; }

    /// <summary>Вакансія може платити щонайменше стільки (SalaryMax ≥ minSalary).</summary>
    public decimal? MinSalary { get; init; }

    /// <summary>Нижня межа вилки не вища за це значення (SalaryMin ≤ maxSalary).</summary>
    public decimal? MaxSalary { get; init; }

    public Currency? Currency { get; init; }

    /// <summary>true — лише відкриті, false — лише закриті, не задано — усі.</summary>
    public bool? IsOpen { get; init; }

    /// <summary>Поле сортування: publishedAt (за замовчуванням), title, salary, createdAt.</summary>
    public string SortBy { get; init; } = "publishedAt";

    public VacancyQuery() => SortDir = "desc";
}
