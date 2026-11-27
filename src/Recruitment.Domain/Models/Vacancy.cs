namespace Recruitment.Domain.Models;

/// <summary>
/// Локальна копія довідника вакансій (dbo.Vacancies). Id приходить ззовні
/// (з VacancyCatalogDb), тому не є IDENTITY.
/// </summary>
public class Vacancy
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string? DepartmentName { get; set; }
    public bool IsOpen { get; set; } = true;
    public DateTime SyncedAt { get; set; }
    public bool IsDeleted { get; set; }
}
