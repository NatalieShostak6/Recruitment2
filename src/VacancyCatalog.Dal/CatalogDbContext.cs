using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using VacancyCatalog.Domain.Common;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal;

/// <summary>
/// Контекст бази VacancyCatalogDb (Проєкт №2 з Лаб. 01), Code-First. Схему генерують міграції з моделей;
/// усі конфігурації сутностей підключаються централізовано в <see cref="OnModelCreating"/>.
/// </summary>
public class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<Vacancy> Vacancies => Set<Vacancy>();
    public DbSet<VacancySkill> VacancySkills => Set<VacancySkill>();

    /// <summary>Усі <c>IEntityTypeConfiguration&lt;T&gt;</c> з цієї збірки — одним викликом.</summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogDbContext).Assembly);

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        // Компанія, відділ і вакансія мають фільтр м'якого видалення, а залежні сутності посилаються на них
        // обов'язковими зв'язками. Узгодженість гарантує домен: Company.MarkDeleted() дозволено лише без
        // відкритих вакансій, і разом із компанією м'яко видаляються її відділи та вакансії.
        optionsBuilder.ConfigureWarnings(w =>
            w.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning));

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditAndSoftDelete();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ApplyAuditAndSoftDelete();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// UpdatedAt для змінених сутностей і м'яке видалення: Remove() сутності <see cref="ISoftDeletable"/>
    /// перетворюється на UPDATE ... SET IsDeleted = 1. Setter-и сутностей приватні, тому значення
    /// ставляться через ChangeTracker, не відкриваючи їх доменному коду.
    /// </summary>
    private void ApplyAuditAndSoftDelete()
    {
        var now = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry is { State: EntityState.Deleted, Entity: ISoftDeletable })
            {
                entry.State = EntityState.Modified;
                entry.Property(nameof(ISoftDeletable.IsDeleted)).CurrentValue = true;
            }

            if (entry is { State: EntityState.Modified, Entity: IAuditable })
            {
                entry.Property(nameof(IAuditable.UpdatedAt)).CurrentValue = now;
            }
        }
    }
}
