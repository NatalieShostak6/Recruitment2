using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Tests.Support;

public static class TestMapper
{
    public static MapperConfiguration CreateConfiguration() =>
        new(cfg => cfg.AddMaps(typeof(VacancyCatalog.Bll.DependencyInjection).Assembly), NullLoggerFactory.Instance);

    public static IMapper Create() => CreateConfiguration().CreateMapper();
}

public static class TestData
{
    /// <summary>Опублікована вакансія (Id = 0, бо її не зберігали): одна навичка, задана вилка й дата публікації.</summary>
    public static Vacancy PublishedVacancy(string title, decimal salaryMax, DateTime publishedAt,
        WorkMode workMode = WorkMode.Hybrid, long companyId = 1)
    {
        var slug = string.Join('-', title.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var vacancy = new Vacancy(companyId, null, title, slug, SeniorityLevel.Middle, EmploymentType.FullTime, workMode);
        vacancy.ChangeSalary(salaryMax / 2, salaryMax, Currency.USD);
        vacancy.AddSkill(1, SkillLevel.Intermediate);
        vacancy.Publish(publishedAt);
        return vacancy;
    }
}
