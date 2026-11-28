using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VacancyCatalog.Dal.Seeding;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal.Configurations;

public sealed class CompanyProfileConfiguration : IEntityTypeConfiguration<CompanyProfile>
{
    public void Configure(EntityTypeBuilder<CompanyProfile> builder)
    {
        builder.ToTable("CompanyProfiles", t =>
        {
            t.HasCheckConstraint("CK_CompanyProfiles_Founded",
                $"[FoundedYear] IS NULL OR [FoundedYear] BETWEEN {CompanyProfile.MinFoundedYear} AND {CompanyProfile.MaxFoundedYear}");
            t.HasCheckConstraint("CK_CompanyProfiles_Employees", "[EmployeeCount] IS NULL OR [EmployeeCount] > 0");
        });

        // Ключ = FK (зв'язок 1:1 налаштовано в CompanyConfiguration). Не IDENTITY: значення бере з компанії.
        builder.HasKey(p => p.CompanyId);
        builder.Property(p => p.CompanyId).ValueGeneratedNever();

        builder.Property(p => p.About).HasMaxLength(CompanyProfile.AboutMaxLength);
        builder.Property(p => p.LogoUrl).HasMaxLength(CompanyProfile.LogoUrlMaxLength);
        builder.Property(p => p.RowVersion).IsRowVersion();
        builder.ConfigureAudit();

        builder.HasData(ReferenceData.CompanyProfiles);
    }
}
