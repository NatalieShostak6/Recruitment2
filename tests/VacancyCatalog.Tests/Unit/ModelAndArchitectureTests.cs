using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using VacancyCatalog.Dal;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Tests.Support;

namespace VacancyCatalog.Tests.Unit;

public class ModelAndArchitectureTests
{
    /// <summary>Модель EF без підключення до сервера: метадані й порівняння зі знімком міграцій.</summary>
    private static CatalogDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<CatalogDbContext>()
            .UseSqlServer("Server=unused;Database=unused;TrustServerCertificate=True")
            .Options);

    [Fact]
    public void Migrations_are_up_to_date_with_the_model()
    {
        using var db = CreateContext();

        // Якщо модель змінили, а міграцію не додали — тест падає (аналог dotnet ef migrations has-pending-model-changes).
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Contains(db.Database.GetMigrations(), m => m.EndsWith("_InitialCreate"));
    }

    [Fact]
    public void Model_has_composite_key_check_constraints_and_unique_indexes()
    {
        using var db = CreateContext();
        // CHECK-обмеження й фільтри індексів зберігаються лише в design-time моделі (саме її бачать міграції).
        var model = db.GetService<IDesignTimeModel>().Model;

        var vacancySkill = model.FindEntityType(typeof(VacancySkill))!;
        Assert.Equal(["VacancyId", "SkillId"], vacancySkill.FindPrimaryKey()!.Properties.Select(p => p.Name));

        var vacancy = model.FindEntityType(typeof(Vacancy))!;
        Assert.Contains(vacancy.GetCheckConstraints(), c => c.Name == "CK_Vacancies_SalaryRange");
        Assert.Equal("decimal(18,2)", vacancy.FindProperty(nameof(Vacancy.SalaryMin))!.GetColumnType());
        var slug = vacancy.GetIndexes().Single(i => i.GetDatabaseName() == "UX_Vacancies_Slug");
        Assert.True(slug.IsUnique);
        Assert.Equal("[IsDeleted] = 0", slug.GetFilter());

        var profile = model.FindEntityType(typeof(CompanyProfile))!;
        Assert.Equal("CompanyId", Assert.Single(profile.FindPrimaryKey()!.Properties).Name); // 1:1: PK = FK
        Assert.Equal(DeleteBehavior.NoAction,
            vacancy.GetForeignKeys().Single(fk => fk.PrincipalEntityType.ClrType == typeof(Company)).DeleteBehavior);
    }

    [Fact]
    public void AutoMapper_configuration_is_valid() =>
        TestMapper.CreateConfiguration().AssertConfigurationIsValid();

    [Fact]
    public void Api_does_not_depend_on_Dal_or_EF_Core()
    {
        // Компілятор додає посилання на збірку, лише коли код її реально використовує.
        var referenced = typeof(Program).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToList();

        Assert.Contains("VacancyCatalog.Bll", referenced);
        Assert.DoesNotContain("VacancyCatalog.Dal", referenced);
        Assert.DoesNotContain(referenced, n => n!.StartsWith("Microsoft.EntityFrameworkCore"));
    }

    [Fact]
    public void Bll_works_through_repositories_not_EF_Core()
    {
        var referenced = typeof(VacancyCatalog.Bll.DependencyInjection).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name).ToList();

        Assert.Contains("VacancyCatalog.Dal", referenced);
        Assert.DoesNotContain(referenced, n => n!.StartsWith("Microsoft.EntityFrameworkCore"));
    }

    [Fact]
    public void Domain_has_no_dependencies()
    {
        var referenced = typeof(Vacancy).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name).Where(n => n!.StartsWith("VacancyCatalog") || n.StartsWith("Microsoft.EntityFrameworkCore"));

        Assert.Empty(referenced);
    }
}
