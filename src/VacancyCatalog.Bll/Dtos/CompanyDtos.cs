using System.ComponentModel.DataAnnotations;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Bll.Dtos;

public sealed class CompanySummaryDto
{
    public long Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public string Industry { get; init; } = string.Empty;
    public string? WebsiteUrl { get; init; }
    public string? ProfileLogoUrl { get; init; }
}

/// <summary>Компанія в списку — проєкція одним SQL-запитом (з кількістю відкритих вакансій).</summary>
public sealed class CompanyListItemDto
{
    public long Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public string Industry { get; init; } = string.Empty;
    public int OpenVacancies { get; init; }
}

public sealed class CompanyProfileDto
{
    public string? About { get; init; }
    public short? FoundedYear { get; init; }
    public int? EmployeeCount { get; init; }
    public string? LogoUrl { get; init; }
}

public sealed class DepartmentDto
{
    public long Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? CostCenter { get; init; }
}

/// <summary>Компанія з профілем і відділами; вакансії — лише з includeVacancies=true (explicit loading).</summary>
public sealed class CompanyDetailsDto
{
    public long Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public string Industry { get; init; } = string.Empty;
    public string? WebsiteUrl { get; init; }
    public CompanyProfileDto? Profile { get; init; }
    public IReadOnlyList<DepartmentDto> Departments { get; init; } = [];

    /// <summary>null, якщо вакансії не запитували (вони не завантажувались з БД).</summary>
    public IReadOnlyList<VacancyListItemDto>? Vacancies { get; set; }
}

public sealed class CreateCompanyDto
{
    [Required, StringLength(Company.NameMaxLength, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [Required, StringLength(Company.SlugMaxLength, MinimumLength = 2)]
    public string Slug { get; init; } = string.Empty;

    [StringLength(Company.IndustryMaxLength)]
    public string? Industry { get; init; }

    [StringLength(Company.WebsiteUrlMaxLength)]
    public string? WebsiteUrl { get; init; }

    public CompanyProfileInputDto? Profile { get; init; }

    public List<CreateDepartmentDto> Departments { get; init; } = [];
}

public sealed class CompanyProfileInputDto
{
    [StringLength(CompanyProfile.AboutMaxLength)]
    public string? About { get; init; }

    [Range(CompanyProfile.MinFoundedYear, CompanyProfile.MaxFoundedYear)]
    public short? FoundedYear { get; init; }

    [Range(1, int.MaxValue)]
    public int? EmployeeCount { get; init; }

    [StringLength(CompanyProfile.LogoUrlMaxLength)]
    public string? LogoUrl { get; init; }
}

public sealed class CreateDepartmentDto
{
    [Required, StringLength(Department.NameMaxLength, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [StringLength(Department.CostCenterMaxLength)]
    public string? CostCenter { get; init; }
}

/// <summary>Параметри GET /api/companies — друга специфікація з іншими критеріями.</summary>
public sealed class CompanyQuery : PageQuery
{
    public static readonly string[] SortFields = ["name", "createdAt", "openVacancies"];

    /// <summary>Пошук у назві компанії.</summary>
    public string? Search { get; init; }

    public string? Industry { get; init; }

    /// <summary>true — лише компанії, що мають відкриті вакансії.</summary>
    public bool? HasOpenVacancies { get; init; }

    /// <summary>Поле сортування: name (за замовчуванням), createdAt, openVacancies.</summary>
    public string SortBy { get; init; } = "name";
}
