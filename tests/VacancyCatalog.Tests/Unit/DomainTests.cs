using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Tests.Unit;

/// <summary>Бізнес-правила живуть у методах сутностей — перевіряються без БД.</summary>
public class DomainTests
{
    private static Vacancy Draft() => new(1, 1, "Middle .NET Developer", "middle-dotnet");

    [Fact]
    public void New_vacancy_is_a_closed_draft()
    {
        var vacancy = Draft();

        Assert.False(vacancy.IsOpen);
        Assert.Null(vacancy.PublishedAt);
        Assert.Equal(Currency.USD, vacancy.Currency);
    }

    [Theory]
    [InlineData("Bad Slug")]
    [InlineData("UPPER")]
    [InlineData("double--dash")]
    public void Slug_must_be_url_friendly(string slug) =>
        Assert.Throws<DomainException>(() => new Vacancy(1, null, "Title", slug));

    [Theory]
    [InlineData(-1, 100)]
    [InlineData(0, 100)]
    [InlineData(500, 100)]
    public void Salary_range_rules_are_enforced_by_the_entity(int min, int max) =>
        Assert.Throws<DomainException>(() => Draft().ChangeSalary(min, max, Currency.EUR));

    [Fact]
    public void Salary_can_be_open_ended()
    {
        var vacancy = Draft();
        vacancy.ChangeSalary(null, 3000, Currency.UAH);

        Assert.Null(vacancy.SalaryMin);
        Assert.Equal(3000, vacancy.SalaryMax);
        Assert.Equal(Currency.UAH, vacancy.Currency);
    }

    [Fact]
    public void Vacancy_without_skills_cannot_be_published() =>
        Assert.Throws<DomainException>(() => Draft().Publish(DateTime.UtcNow));

    [Fact]
    public void Publish_and_close_follow_the_lifecycle()
    {
        var vacancy = Draft();
        vacancy.AddSkill(1, SkillLevel.Advanced);
        var now = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

        vacancy.Publish(now);
        Assert.True(vacancy.IsOpen);
        Assert.Equal(now, vacancy.PublishedAt);
        Assert.Throws<DomainException>(() => vacancy.Publish(now));

        vacancy.Close();
        Assert.False(vacancy.IsOpen);
        Assert.Throws<DomainException>(() => vacancy.Close());
    }

    [Fact]
    public void The_same_skill_cannot_be_added_twice()
    {
        var vacancy = Draft();
        vacancy.AddSkill(5, SkillLevel.Basic);

        Assert.Throws<DomainException>(() => vacancy.AddSkill(5, SkillLevel.Expert));
        Assert.Single(vacancy.Skills);
    }

    [Fact]
    public void Open_vacancy_keeps_at_least_one_skill()
    {
        var vacancy = Draft();
        vacancy.AddSkill(1, SkillLevel.Advanced);
        vacancy.Publish(DateTime.UtcNow);

        Assert.Throws<DomainException>(() => vacancy.RemoveSkill(1));
        Assert.Throws<EntityNotFoundException>(() => vacancy.RemoveSkill(42));
    }

    [Fact]
    public void Company_with_open_vacancies_cannot_be_deleted()
    {
        var company = new Company("Acme", "acme");
        var vacancy = Support.TestData.PublishedVacancy("Dev", 1000, DateTime.UtcNow);
        // Колекцію вакансій компанії EF заповнює через поле; у тесті — так само, через рефлексію.
        var field = typeof(Company).GetField("_vacancies", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        ((List<Vacancy>)field.GetValue(company)!).Add(vacancy);

        Assert.Throws<DomainException>(company.MarkDeleted);

        vacancy.Close();
        var department = company.AddDepartment("Backend");
        company.MarkDeleted();

        Assert.True(company.IsDeleted);
        Assert.True(vacancy.IsDeleted);
        Assert.True(department.IsDeleted);
    }

    [Fact]
    public void Company_profile_rules()
    {
        var company = new Company("Acme", "acme");

        Assert.Throws<DomainException>(() => company.SetProfile(null, 1700, null, null));
        Assert.Throws<DomainException>(() => company.SetProfile(null, null, 0, null));

        var profile = company.SetProfile("About", 2020, 10, null);
        Assert.Same(company, profile.Company);
        Assert.Same(profile, company.SetProfile("Updated", 2021, 12, null)); // 1:1 — той самий профіль
    }
}
