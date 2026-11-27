using System.ComponentModel.DataAnnotations;

namespace Recruitment.Bll.Dtos;

/// <summary>Вакансія з локальної копії довідника.</summary>
public sealed class VacancyDto
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string? DepartmentName { get; set; }
    public bool IsOpen { get; set; }
    public DateTime SyncedAt { get; set; }
}

/// <summary>
/// Додавання вакансії до локальної копії. Id задається ззовні — той самий, що в VacancyCatalogDb.
/// </summary>
public sealed class CreateVacancyDto
{
    [Range(1, long.MaxValue)]
    public long Id { get; set; }

    [Required, StringLength(200, MinimumLength = 2)]
    public string Title { get; set; } = string.Empty;

    [Required, StringLength(200, MinimumLength = 2)]
    public string CompanyName { get; set; } = string.Empty;

    [StringLength(100)]
    public string? DepartmentName { get; set; }

    public bool IsOpen { get; set; } = true;
}

public sealed class UpdateVacancyDto
{
    [Required, StringLength(200, MinimumLength = 2)]
    public string Title { get; set; } = string.Empty;

    [Required, StringLength(200, MinimumLength = 2)]
    public string CompanyName { get; set; } = string.Empty;

    [StringLength(100)]
    public string? DepartmentName { get; set; }

    public bool IsOpen { get; set; } = true;
}
