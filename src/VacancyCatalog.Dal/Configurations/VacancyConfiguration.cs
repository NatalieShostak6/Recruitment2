using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal.Configurations;

public sealed class VacancyConfiguration : IEntityTypeConfiguration<Vacancy>
{
    private const string OpenAndNotDeleted = "[IsOpen] = 1 AND [IsDeleted] = 0";

    public void Configure(EntityTypeBuilder<Vacancy> builder)
    {
        builder.ToTable("Vacancies", t =>
        {
            t.HasCheckConstraint("CK_Vacancies_EmpType", ModelConventions.InEnum<EmploymentType>("EmploymentType"));
            t.HasCheckConstraint("CK_Vacancies_WorkMode", ModelConventions.InEnum<WorkMode>("WorkMode"));
            t.HasCheckConstraint("CK_Vacancies_Seniority", ModelConventions.InEnum<SeniorityLevel>("SeniorityLevel"));
            t.HasCheckConstraint("CK_Vacancies_Currency", ModelConventions.InEnum<Currency>("Currency"));
            t.HasCheckConstraint("CK_Vacancies_SalaryPositive",
                "([SalaryMin] IS NULL OR [SalaryMin] > 0) AND ([SalaryMax] IS NULL OR [SalaryMax] > 0)");
            t.HasCheckConstraint("CK_Vacancies_SalaryRange",
                "[SalaryMin] IS NULL OR [SalaryMax] IS NULL OR [SalaryMin] <= [SalaryMax]");
        });

        builder.HasKey(v => v.Id);

        builder.Property(v => v.Title).IsRequired().HasMaxLength(Vacancy.TitleMaxLength);
        builder.Property(v => v.Slug).IsRequired().HasMaxLength(Vacancy.SlugMaxLength);
        builder.Property(v => v.Description); // nvarchar(max), NULL
        builder.Property(v => v.City).HasMaxLength(Vacancy.CityMaxLength);
        builder.Property(v => v.EmploymentType).HasEnumColumn(20, EmploymentType.FullTime);
        builder.Property(v => v.WorkMode).HasEnumColumn(20, WorkMode.Hybrid);
        builder.Property(v => v.SeniorityLevel).HasEnumColumn(20, SeniorityLevel.Middle);
        builder.Property(v => v.SalaryMin).HasColumnType("decimal(18,2)");
        builder.Property(v => v.SalaryMax).HasColumnType("decimal(18,2)");
        builder.Property(v => v.Currency).HasConversion<string>()
            .HasColumnType("char(3)").IsUnicode(false).HasMaxLength(3)
            .HasDefaultValue(Currency.USD).ValueGeneratedNever();
        builder.Property(v => v.IsOpen);
        builder.Property(v => v.PublishedAt).HasColumnType("datetime2(3)");
        builder.Property(v => v.RowVersion).IsRowVersion();
        builder.ConfigureAudit();
        builder.ConfigureSoftDelete();

        // Навігація Skills — read-only колекція; EF пише в поле _skills.
        builder.Navigation(v => v.Skills).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Відділ необов'язковий; NO ACTION — та сама причина, що й для Company → Vacancies.
        builder.HasOne(v => v.Department)
            .WithMany()
            .HasForeignKey(v => v.DepartmentId)
            .OnDelete(DeleteBehavior.NoAction);

        // ІНДЕКСИ — кожен під конкретний запит (як у schema.sql Лаб. 01).

        // Сторінка вакансії за slug; дубль → 409.
        builder.HasIndex(v => v.Slug).IsUnique().HasFilter(ModelConventions.NotDeletedFilter)
            .HasDatabaseName("UX_Vacancies_Slug");

        // Стрічка відкритих вакансій, найновіші згори: фільтрований індекс з INCLUDE.
        builder.HasIndex(v => v.PublishedAt).IsDescending()
            .IncludeProperties(v => new { v.Title, v.CompanyId, v.City, v.WorkMode, v.SeniorityLevel, v.SalaryMin, v.SalaryMax, v.Currency })
            .HasFilter(OpenAndNotDeleted)
            .HasDatabaseName("IX_Vacancies_Feed");

        // Кабінет роботодавця: вакансії компанії по відділах. Покриває і FK CompanyId.
        builder.HasIndex(v => new { v.CompanyId, v.DepartmentId })
            .IncludeProperties(v => new { v.Title, v.IsOpen })
            .HasFilter(ModelConventions.NotDeletedFilter)
            .HasDatabaseName("IX_Vacancies_Company_Department");

        // Фасетний фільтр за рівнем і форматом роботи.
        builder.HasIndex(v => new { v.SeniorityLevel, v.WorkMode, v.City })
            .HasFilter(OpenAndNotDeleted)
            .HasDatabaseName("IX_Vacancies_Seniority_WorkMode");
    }
}
