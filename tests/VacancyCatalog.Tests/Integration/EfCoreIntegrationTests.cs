using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;
using VacancyCatalog.Dal;
using VacancyCatalog.Dal.Seeding;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.Exceptions;
using VacancyCatalog.Tests.Support;

namespace VacancyCatalog.Tests.Integration;

[Collection(SqlServerCollection.Name)]
public class EfCoreIntegrationTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Migration_creates_schema_with_constraints_and_reference_data()
    {
        await using var db = fixture.CreateContext();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(20, await db.Skills.CountAsync());   // HasData
        Assert.Equal(8, await db.Departments.CountAsync()); // HasData
        var checks = await db.Database
            .SqlQuery<string>($"SELECT name AS Value FROM sys.check_constraints").ToListAsync();
        Assert.Contains("CK_Vacancies_SalaryRange", checks);
        Assert.Contains("CK_VacancySkills_Level", checks);
    }

    [Fact]
    public async Task Seeding_is_idempotent()
    {
        await using var db = fixture.CreateContext();
        var before = await db.Vacancies.IgnoreQueryFilters().CountAsync();
        var mandatoryLinksBefore = await db.VacancySkills.CountAsync();

        var inserted = await CatalogDataSeeder.SeedAsync(db, NullLogger.Instance);

        Assert.Equal(0, inserted);
        Assert.Equal(before, await db.Vacancies.IgnoreQueryFilters().CountAsync());
        Assert.Equal(mandatoryLinksBefore, await db.VacancySkills.CountAsync());
        Assert.Equal("Senior .NET Developer", (await db.Vacancies.FindAsync(1L))!.Title); // Id як у seed.sql Лаб. 01
    }

    [Fact]
    public async Task Eager_loading_uses_one_sql_query()
    {
        var counter = new SqlCommandCounter();
        await using var db = fixture.CreateContext(counter);

        var vacancy = await new UnitOfWork(db).Vacancies.GetWithDetailsAsync(1);

        Assert.Single(counter.Commands);
        Assert.Equal("Softonix", vacancy!.Company.Name);
        Assert.NotNull(vacancy.Company.Profile);
        Assert.Equal("Backend", vacancy.Department!.Name);
        Assert.Equal(7, vacancy.Skills.Count);
        Assert.All(vacancy.Skills, s => Assert.NotNull(s.Skill));
    }

    [Fact]
    public async Task Explicit_loading_uses_a_second_query_only_when_needed()
    {
        var counter = new SqlCommandCounter();
        await using (var db = fixture.CreateContext(counter))
        {
            var company = await new UnitOfWork(db).Companies.GetWithVacanciesAsync(3, includeVacancies: false);
            Assert.Single(counter.Commands);
            Assert.Empty(company!.Vacancies);
            Assert.Equal(3, company.Departments.Count);
        }

        counter.Commands.Clear();
        await using (var db = fixture.CreateContext(counter))
        {
            var company = await new UnitOfWork(db).Companies.GetWithVacanciesAsync(3, includeVacancies: true);
            Assert.Equal(2, counter.Commands.Count);
            Assert.Contains("Explicit loading #2", counter.Commands[1]);
            Assert.True(company!.Vacancies.Count >= 3);
        }
    }

    [Fact]
    public async Task Many_to_many_query_filters_by_link_fields()
    {
        await using var db = fixture.CreateContext();
        var repository = new UnitOfWork(db).VacancySkills;

        var docker = await repository.FindVacanciesBySkillAsync(11, SkillLevel.Advanced, mandatoryOnly: false,
            openOnly: true, addedSince: null);
        var englishMandatory = await repository.FindVacanciesBySkillAsync(16, null, mandatoryOnly: true,
            openOnly: false, addedSince: null);

        var match = Assert.Single(docker); // Docker Advanced+: лише DevOps (Expert); .NET і Data Engineer — Intermediate
        Assert.Equal("DevOps Engineer", match.VacancyTitle);
        Assert.Equal("GreenCity Tech", match.CompanyName);
        Assert.Equal(SkillLevel.Expert, match.RequiredLevel);
        Assert.All(englishMandatory, m => Assert.True(m.IsMandatory));
        Assert.Contains(englishMandatory, m => m.VacancyTitle == "Junior QA Engineer");
    }

    [Fact]
    public async Task Paging_total_count_is_the_number_of_matching_rows_in_the_database()
    {
        var counter = new SqlCommandCounter();
        await using var db = fixture.CreateContext(counter);
        var service = new VacancyService(new UnitOfWork(db), TestMapper.Create(), TimeProvider.System,
            NullLogger<VacancyService>.Instance);
        var expectedTotal = await db.Vacancies.CountAsync();
        counter.Commands.Clear();

        var page = await service.GetListAsync(new VacancyQuery { Page = 2, PageSize = 5 }, CancellationToken.None);

        Assert.Equal(expectedTotal, page.TotalCount);
        Assert.Equal(Math.Min(5, expectedTotal - 5), page.Items.Count);
        Assert.Equal(2, counter.Commands.Count);                    // COUNT(*) + сторінка
        Assert.Contains("COUNT(*)", counter.Commands[0]);
        Assert.Contains("OFFSET", counter.Commands[1]);             // Skip/Take виконано в SQL
    }

    [Fact]
    public async Task Filtering_by_skill_and_sorting_by_salary_run_in_sql()
    {
        await using var db = fixture.CreateContext();
        var service = new VacancyService(new UnitOfWork(db), TestMapper.Create(), TimeProvider.System,
            NullLogger<VacancyService>.Instance);

        var page = await service.GetListAsync(new VacancyQuery
        {
            Skill = "Docker", IsOpen = true, SortBy = "salary", SortDir = "desc"
        }, CancellationToken.None);

        Assert.Equal(["Senior .NET Developer", "DevOps Engineer", "Data Engineer"],
            page.Items.Select(v => v.Title).ToArray());
    }

    [Fact]
    public async Task Unique_index_violation_becomes_conflict()
    {
        // Обхід перевірки сервісу (гонка двох запитів): спрацьовує UNIQUE-індекс БД.
        await using var db = fixture.CreateContext();
        var uow = new UnitOfWork(db);
        await uow.Vacancies.AddAsync(new Vacancy(1, null, "Duplicate", "softonix-senior-dotnet-developer"));

        var error = await Assert.ThrowsAsync<ConflictException>(() => uow.SaveChangesAsync());

        Assert.Equal("duplicate_key", error.ErrorCode);
        Assert.Contains("slug", error.Message);
    }

    [Fact]
    public async Task Check_constraint_rejects_invalid_salary_written_around_the_domain()
    {
        await using var db = fixture.CreateContext();

        var error = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlRawAsync(
            "INSERT INTO Vacancies (CompanyId, Title, Slug, EmploymentType, WorkMode, SeniorityLevel, Currency, IsOpen, SalaryMin, SalaryMax) " +
            "VALUES (1, N'Broken', N'broken-range', N'FullTime', N'Remote', N'Middle', 'USD', 0, 5000, 1000)"));

        Assert.Equal(547, error.Number);
        Assert.Contains("CK_Vacancies_SalaryRange", error.Message);
    }

    [Fact]
    public async Task Soft_delete_hides_the_row_and_frees_the_slug()
    {
        long id;
        await using (var db = fixture.CreateContext())
        {
            var uow = new UnitOfWork(db);
            var vacancy = new Vacancy(2, 4, "Temp vacancy", "temp-soft-delete");
            await uow.Vacancies.AddAsync(vacancy);
            await uow.SaveChangesAsync();
            id = vacancy.Id;

            uow.Vacancies.Delete(vacancy); // Remove() → UPDATE IsDeleted = 1
            await uow.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext())
        {
            var uow = new UnitOfWork(db);
            Assert.Null(await uow.Vacancies.GetByIdAsync(id));
            var deleted = await db.Vacancies.IgnoreQueryFilters().SingleAsync(v => v.Id == id);
            Assert.True(deleted.IsDeleted);
            Assert.NotNull(deleted.UpdatedAt);

            await uow.Vacancies.AddAsync(new Vacancy(2, 4, "Temp vacancy again", "temp-soft-delete"));
            await uow.SaveChangesAsync(); // фільтрований UNIQUE: slug знову вільний
        }
    }
}
