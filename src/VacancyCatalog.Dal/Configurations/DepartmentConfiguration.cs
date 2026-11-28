using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VacancyCatalog.Dal.Seeding;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal.Configurations;

public sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("Departments");
        builder.HasKey(d => d.Id);

        builder.Property(d => d.Name).IsRequired().HasMaxLength(Department.NameMaxLength);
        builder.Property(d => d.CostCenter).HasMaxLength(Department.CostCenterMaxLength);
        builder.Property(d => d.RowVersion).IsRowVersion();
        builder.ConfigureAudit();
        builder.ConfigureSoftDelete();

        // Запит «відділи компанії» (форма створення вакансії). Замінює стандартний FK-індекс EF.
        builder.HasIndex(d => d.CompanyId).HasFilter(ModelConventions.NotDeletedFilter)
            .HasDatabaseName("IX_Departments_CompanyId");

        builder.HasData(ReferenceData.Departments);
    }
}
