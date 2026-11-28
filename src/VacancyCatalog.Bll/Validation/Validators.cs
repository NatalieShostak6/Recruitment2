using FluentValidation;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Bll.Dtos;

namespace VacancyCatalog.Bll.Validation;

// FluentValidation — СКЛАДНІ правила, яких немає в DataAnnotations на DTO (там лише Required/StringLength/Range).
// Автоматична валідація через FluentValidation.AspNetCore застаріла: валідатори реєструються в DI
// (FluentValidation.DependencyInjectionExtensions) і викликаються в контролерах явно.

internal static class Rules
{
    public const string SlugPattern = "^[a-z0-9]+(-[a-z0-9]+)*$";
    public const string SlugMessage = "Slug may contain only lowercase latin letters, digits and single '-' between them.";

    public static IRuleBuilderOptions<T, string> Slug<T>(this IRuleBuilder<T, string> rule) =>
        rule.Matches(SlugPattern).WithMessage(SlugMessage);

    /// <summary>Зарплатна вилка: межі додатні, мінімум ≤ максимум.</summary>
    public static void SalaryRange<T>(this AbstractValidator<T> validator,
        Func<T, decimal?> min, Func<T, decimal?> max)
    {
        validator.RuleFor(x => min(x)).GreaterThan(0).OverridePropertyName("SalaryMin")
            .When(x => min(x) is not null);
        validator.RuleFor(x => max(x)).GreaterThan(0).OverridePropertyName("SalaryMax")
            .When(x => max(x) is not null);
        validator.RuleFor(x => min(x)).LessThanOrEqualTo(x => max(x)).OverridePropertyName("SalaryMin")
            .WithMessage("SalaryMin must not exceed SalaryMax.")
            .When(x => min(x) is not null && max(x) is not null);
    }

    public static void Paging<T>(this AbstractValidator<T> validator) where T : PageQuery
    {
        validator.RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        validator.RuleFor(x => x.PageSize).GreaterThanOrEqualTo(1)
            .WithMessage($"PageSize must be at least 1 (values above {PageQuery.MaxPageSize} are capped).");
        validator.RuleFor(x => x.SortDir)
            .Must(d => d.Equals("asc", StringComparison.OrdinalIgnoreCase) || d.Equals("desc", StringComparison.OrdinalIgnoreCase))
            .WithMessage("SortDir must be 'asc' or 'desc'.");
    }
}

public sealed class CreateVacancyDtoValidator : AbstractValidator<CreateVacancyDto>
{
    public CreateVacancyDtoValidator()
    {
        RuleFor(x => x.Slug).Slug();
        RuleFor(x => x.DepartmentId).GreaterThan(0).When(x => x.DepartmentId is not null);
        RuleFor(x => x.SeniorityLevel).IsInEnum();
        RuleFor(x => x.EmploymentType).IsInEnum();
        RuleFor(x => x.WorkMode).IsInEnum();
        RuleFor(x => x.Currency).IsInEnum();
        this.SalaryRange(x => x.SalaryMin, x => x.SalaryMax);

        RuleFor(x => x.Skills)
            .Must(skills => skills.Select(s => s.SkillId).Distinct().Count() == skills.Count)
            .WithMessage("Each skill may be listed only once.");
        RuleForEach(x => x.Skills).SetValidator(new AddVacancySkillDtoValidator());
    }
}

public sealed class UpdateVacancyDtoValidator : AbstractValidator<UpdateVacancyDto>
{
    public UpdateVacancyDtoValidator()
    {
        RuleFor(x => x.DepartmentId).GreaterThan(0).When(x => x.DepartmentId is not null);
        RuleFor(x => x.SeniorityLevel).IsInEnum();
        RuleFor(x => x.EmploymentType).IsInEnum();
        RuleFor(x => x.WorkMode).IsInEnum();
    }
}

public sealed class ChangeSalaryDtoValidator : AbstractValidator<ChangeSalaryDto>
{
    public ChangeSalaryDtoValidator()
    {
        RuleFor(x => x.Currency).IsInEnum();
        this.SalaryRange(x => x.SalaryMin, x => x.SalaryMax);
    }
}

public sealed class AddVacancySkillDtoValidator : AbstractValidator<AddVacancySkillDto>
{
    public AddVacancySkillDtoValidator() => RuleFor(x => x.RequiredLevel).IsInEnum();
}

public sealed class VacancyQueryValidator : AbstractValidator<VacancyQuery>
{
    public VacancyQueryValidator()
    {
        this.Paging();
        RuleFor(x => x.SortBy)
            .Must(s => VacancyQuery.SortFields.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"SortBy must be one of: {string.Join(", ", VacancyQuery.SortFields)}.");
        RuleFor(x => x.Seniority).IsInEnum();
        RuleFor(x => x.WorkMode).IsInEnum();
        RuleFor(x => x.EmploymentType).IsInEnum();
        RuleFor(x => x.Currency).IsInEnum();
        RuleFor(x => x.MinSalary).LessThanOrEqualTo(x => x.MaxSalary)
            .When(x => x.MinSalary is not null && x.MaxSalary is not null)
            .WithMessage("MinSalary must not exceed MaxSalary.");
    }
}

public sealed class CompanyQueryValidator : AbstractValidator<CompanyQuery>
{
    public CompanyQueryValidator()
    {
        this.Paging();
        RuleFor(x => x.SortBy)
            .Must(s => CompanyQuery.SortFields.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"SortBy must be one of: {string.Join(", ", CompanyQuery.SortFields)}.");
    }
}

public sealed class CreateCompanyDtoValidator : AbstractValidator<CreateCompanyDto>
{
    public CreateCompanyDtoValidator()
    {
        RuleFor(x => x.Slug).Slug();
        RuleFor(x => x.WebsiteUrl)
            .Must(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            .When(x => !string.IsNullOrWhiteSpace(x.WebsiteUrl))
            .WithMessage("WebsiteUrl must be an absolute http(s) URL.");
        RuleFor(x => x.Departments)
            .Must(d => d.Select(x => x.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == d.Count)
            .WithMessage("Department names must be unique within the company.");
    }
}

public sealed class CreateSkillDtoValidator : AbstractValidator<CreateSkillDto>
{
    public CreateSkillDtoValidator() => RuleFor(x => x.Category).IsInEnum();
}

public sealed class SkillVacanciesQueryValidator : AbstractValidator<SkillVacanciesQuery>
{
    public SkillVacanciesQueryValidator() => RuleFor(x => x.MinLevel).IsInEnum();
}
