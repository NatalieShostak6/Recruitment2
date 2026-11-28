using VacancyCatalog.Domain.Common;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Domain.Entities;

/// <summary>
/// Компанія-роботодавець (таблиця Companies). Зв'язки: 1:1 з <see cref="CompanyProfile"/>,
/// 1:N з <see cref="Department"/> і <see cref="Vacancy"/>.
/// </summary>
public class Company : IAuditable, ISoftDeletable
{
    public const int NameMaxLength = 200;
    public const int SlugMaxLength = 100;
    public const int IndustryMaxLength = 100;
    public const int WebsiteUrlMaxLength = 300;
    public const string DefaultIndustry = "IT";

    private readonly List<Department> _departments = [];
    private readonly List<Vacancy> _vacancies = [];

    private Company() { } // для EF Core

    public Company(string name, string slug, string? industry = null, string? websiteUrl = null)
    {
        Slug = Guard.Slug(slug, SlugMaxLength);
        UpdateDetails(name, industry, websiteUrl);
    }

    public long Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public string Industry { get; private set; } = DefaultIndustry;
    public string? WebsiteUrl { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public bool IsDeleted { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public CompanyProfile? Profile { get; private set; }                // 1:1
    public IReadOnlyCollection<Department> Departments => _departments; // 1:N
    public IReadOnlyCollection<Vacancy> Vacancies => _vacancies;        // 1:N

    public void UpdateDetails(string name, string? industry, string? websiteUrl)
    {
        Name = Guard.Text(name, nameof(Name), NameMaxLength);
        Industry = Guard.OptionalText(industry, nameof(Industry), IndustryMaxLength) ?? DefaultIndustry;
        WebsiteUrl = Guard.OptionalText(websiteUrl, nameof(WebsiteUrl), WebsiteUrlMaxLength);
    }

    /// <summary>Створює або оновлює профіль (1:1): ключ профілю — це Id компанії.</summary>
    public CompanyProfile SetProfile(string? about, short? foundedYear, int? employeeCount, string? logoUrl)
    {
        Profile ??= new CompanyProfile(this);
        Profile.Update(about, foundedYear, employeeCount, logoUrl);
        return Profile;
    }

    public Department AddDepartment(string name, string? costCenter = null)
    {
        var department = new Department(this, name, costCenter);
        _departments.Add(department);
        return department;
    }

    /// <summary>
    /// М'яке видалення разом із відділами й (закритими) вакансіями — щоб не лишилось «живих» рядків,
    /// які посилаються на видалену компанію. Правило: компанію з відкритими вакансіями видалити не можна.
    /// Колекції треба завантажити заздалегідь (explicit loading у репозиторії).
    /// </summary>
    public void MarkDeleted()
    {
        if (_vacancies.Any(v => v.IsOpen && !v.IsDeleted))
        {
            throw new DomainException("Company has open vacancies; close them before deleting the company.");
        }

        foreach (var vacancy in _vacancies)
        {
            vacancy.MarkDeleted();
        }

        foreach (var department in _departments)
        {
            department.MarkDeleted();
        }

        IsDeleted = true;
    }
}
