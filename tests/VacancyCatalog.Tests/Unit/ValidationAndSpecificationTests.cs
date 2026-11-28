using VacancyCatalog.Bll.Common;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Specifications;
using VacancyCatalog.Bll.Validation;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Tests.Support;

namespace VacancyCatalog.Tests.Unit;

public class ValidatorTests
{
    [Fact]
    public void Create_vacancy_validator_checks_complex_rules()
    {
        var result = new CreateVacancyDtoValidator().Validate(new CreateVacancyDto
        {
            CompanyId = 1,
            Title = "Valid title",
            Slug = "Not A Slug",
            SalaryMin = 5000,
            SalaryMax = 1000,
            WorkMode = (WorkMode)42,
            Skills = [new() { SkillId = 1 }, new() { SkillId = 1 }]
        });

        var fields = result.Errors.Select(e => e.PropertyName).ToHashSet();
        Assert.Contains("Slug", fields);
        Assert.Contains("SalaryMin", fields);
        Assert.Contains("WorkMode", fields);
        Assert.Contains("Skills", fields);
    }

    [Fact]
    public void Valid_vacancy_passes() =>
        Assert.True(new CreateVacancyDtoValidator().Validate(new CreateVacancyDto
        {
            CompanyId = 1, Title = "Valid title", Slug = "valid-slug-2", SalaryMin = 1000, SalaryMax = 2000,
            Skills = [new() { SkillId = 1 }, new() { SkillId = 2 }]
        }).IsValid);

    [Fact]
    public void Query_validator_rejects_unknown_sort_field_and_page_zero()
    {
        var result = new VacancyQueryValidator().Validate(new VacancyQuery { Page = 0, SortBy = "password", SortDir = "up" });

        Assert.Equal(["Page", "SortBy", "SortDir"], result.Errors.Select(e => e.PropertyName).Order().ToArray());
    }

    [Fact]
    public void Page_size_is_capped_not_rejected()
    {
        var query = new VacancyQuery { PageSize = 500, Page = 3 };

        Assert.True(new VacancyQueryValidator().Validate(query).IsValid);
        Assert.Equal(PageQuery.MaxPageSize, query.EffectivePageSize);
        Assert.Equal(200, query.Skip);
    }
}

/// <summary>
/// Специфікація не залежить від EF Core — Ardalis.Specification вміє застосувати її до колекції в пам'яті.
/// </summary>
public class SpecificationTests
{
    private static readonly DateTime Day = new(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);

    private static List<Vacancy> Vacancies() =>
    [
        TestData.PublishedVacancy("Alpha", 3000, Day.AddDays(1), WorkMode.Remote),
        TestData.PublishedVacancy("Bravo", 5000, Day.AddDays(2), WorkMode.Onsite),
        TestData.PublishedVacancy("Charlie", 1000, Day.AddDays(3), WorkMode.Remote),
        TestData.PublishedVacancy("Delta", 4000, Day.AddDays(4), WorkMode.Remote, companyId: 2)
    ];

    [Fact]
    public void Default_order_is_newest_first()
    {
        var titles = new VacancyFilterSpec(new VacancyQuery()).Evaluate(Vacancies()).Select(v => v.Title);

        Assert.Equal(["Delta", "Charlie", "Bravo", "Alpha"], titles);
    }

    [Fact]
    public void Filters_sorting_and_paging_are_combined()
    {
        var spec = new VacancyFilterSpec(new VacancyQuery
        {
            WorkMode = WorkMode.Remote, MinSalary = 2000, SortBy = "salary", SortDir = "asc", Page = 1, PageSize = 1
        });

        var page = spec.Evaluate(Vacancies()).ToList();

        Assert.Equal("Alpha", Assert.Single(page).Title); // Remote і SalaryMax ≥ 2000: Alpha(3000), Delta(4000)
    }

    [Fact]
    public void Second_page_skips_the_first()
    {
        var spec = new VacancyFilterSpec(new VacancyQuery { SortBy = "title", SortDir = "asc", Page = 2, PageSize = 3 });

        Assert.Equal("Delta", Assert.Single(spec.Evaluate(Vacancies())).Title);
    }

    [Fact]
    public void Company_filter_and_closed_vacancies()
    {
        var list = Vacancies();
        list[3].Close();

        Assert.Empty(new VacancyFilterSpec(new VacancyQuery { CompanyId = 2, IsOpen = true }).Evaluate(list));
        Assert.Single(new VacancyFilterSpec(new VacancyQuery { CompanyId = 2 }).Evaluate(list));
    }
}
