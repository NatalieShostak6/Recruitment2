using VacancyCatalog.Domain.Common;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Domain.Entities;

/// <summary>
/// Вакансія (таблиця Vacancies) — центральна сутність каталогу й аналог CatalogItem з eShop.
/// Бізнес-правила живуть у методах сутності, а не у відкритих setter-ах:
/// зарплатна вилка перевіряється в <see cref="ChangeSalary"/>, життєвий цикл
/// «чернетка → відкрита → закрита» керується <see cref="Publish"/> / <see cref="Close"/>,
/// набір навичок — <see cref="AddSkill"/> / <see cref="RemoveSkill"/>.
/// </summary>
public class Vacancy : IAuditable, ISoftDeletable
{
    public const int TitleMaxLength = 200;
    public const int SlugMaxLength = 150;
    public const int CityMaxLength = 100;
    public const int MaxSkills = 30;

    private readonly List<VacancySkill> _skills = [];

    private Vacancy() { } // для EF Core

    public Vacancy(long companyId, long? departmentId, string title, string slug,
        SeniorityLevel seniorityLevel = SeniorityLevel.Middle,
        EmploymentType employmentType = EmploymentType.FullTime,
        WorkMode workMode = WorkMode.Hybrid,
        string? city = null, string? description = null)
    {
        Guard.Positive(companyId, nameof(CompanyId));
        CompanyId = companyId;
        Slug = Guard.Slug(slug, SlugMaxLength);
        Currency = Currency.USD;
        UpdateDetails(departmentId, title, description, seniorityLevel, employmentType, workMode, city);
    }

    public long Id { get; private set; }
    public long CompanyId { get; private set; }
    public Company Company { get; private set; } = null!;
    public long? DepartmentId { get; private set; }
    public Department? Department { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public EmploymentType EmploymentType { get; private set; }
    public WorkMode WorkMode { get; private set; }
    public SeniorityLevel SeniorityLevel { get; private set; }
    public string? City { get; private set; }
    public decimal? SalaryMin { get; private set; }
    public decimal? SalaryMax { get; private set; }
    public Currency Currency { get; private set; }

    /// <summary>Нова вакансія — чернетка (закрита, не опублікована).</summary>
    public bool IsOpen { get; private set; }
    public DateTime? PublishedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public bool IsDeleted { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    /// <summary>Навички (M:N через проміжну сутність <see cref="VacancySkill"/>).</summary>
    public IReadOnlyCollection<VacancySkill> Skills => _skills;

    public void UpdateDetails(long? departmentId, string title, string? description,
        SeniorityLevel seniorityLevel, EmploymentType employmentType, WorkMode workMode, string? city)
    {
        if (departmentId is not null)
        {
            Guard.Positive(departmentId.Value, nameof(DepartmentId));
        }

        DepartmentId = departmentId;
        Title = Guard.Text(title, nameof(Title), TitleMaxLength);
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        SeniorityLevel = seniorityLevel;
        EmploymentType = employmentType;
        WorkMode = workMode;
        City = Guard.OptionalText(city, nameof(City), CityMaxLength);
    }

    /// <summary>Зарплатна вилка: обидві межі додатні, мінімум не більший за максимум (CK_Vacancies_Salary*).</summary>
    public void ChangeSalary(decimal? salaryMin, decimal? salaryMax, Currency currency)
    {
        if (salaryMin is <= 0 || salaryMax is <= 0)
        {
            throw new DomainException("Salary must be positive.");
        }

        if (salaryMin > salaryMax)
        {
            throw new DomainException("SalaryMin must not exceed SalaryMax.");
        }

        SalaryMin = salaryMin;
        SalaryMax = salaryMax;
        Currency = currency;
    }

    /// <summary>
    /// Публікує (або перевідкриває) вакансію: вона з'являється в стрічці з датою публікації.
    /// Без жодної навички публікувати не можна — колекцію <see cref="Skills"/> треба завантажити.
    /// </summary>
    public void Publish(DateTime publishedAtUtc)
    {
        if (IsOpen)
        {
            throw new DomainException("Vacancy is already open.");
        }

        if (_skills.Count == 0)
        {
            throw new DomainException("Add at least one skill before publishing the vacancy.");
        }

        IsOpen = true;
        PublishedAt = publishedAtUtc;
    }

    public void Close()
    {
        if (!IsOpen)
        {
            throw new DomainException("Vacancy is already closed.");
        }

        IsOpen = false;
    }

    /// <summary>
    /// Додає вимогу до навички. Колекцію <see cref="Skills"/> треба завантажити заздалегідь
    /// (eager loading у репозиторії), інакше правило «без дублів» не можна перевірити.
    /// </summary>
    public VacancySkill AddSkill(long skillId, SkillLevel requiredLevel, bool isMandatory = true)
    {
        Guard.Positive(skillId, nameof(skillId));

        if (_skills.Any(s => s.SkillId == skillId))
        {
            throw new DomainException($"Skill {skillId} is already required by this vacancy.");
        }

        if (_skills.Count >= MaxSkills)
        {
            throw new DomainException($"A vacancy may require at most {MaxSkills} skills.");
        }

        var vacancySkill = new VacancySkill(this, skillId, requiredLevel, isMandatory);
        _skills.Add(vacancySkill);
        return vacancySkill;
    }

    public void RemoveSkill(long skillId)
    {
        var vacancySkill = _skills.FirstOrDefault(s => s.SkillId == skillId)
            ?? throw new EntityNotFoundException("VacancySkill", $"{Id}/{skillId}");

        if (IsOpen && _skills.Count == 1)
        {
            throw new DomainException("An open vacancy must keep at least one skill.");
        }

        _skills.Remove(vacancySkill);
    }

    /// <summary>М'яке видалення: вакансія зникає з каталогу, slug звільняється (фільтрований UNIQUE).</summary>
    public void MarkDeleted()
    {
        IsOpen = false;
        IsDeleted = true;
    }
}
