using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VacancyCatalog.Dal.Seeding;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal.Configurations;

public sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("Companies", t =>
            t.HasCheckConstraint("CK_Companies_Slug", "[Slug] NOT LIKE N'% %'"));

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Name).IsRequired().HasMaxLength(Company.NameMaxLength);
        builder.Property(c => c.Slug).IsRequired().HasMaxLength(Company.SlugMaxLength);
        builder.Property(c => c.Industry).IsRequired().HasMaxLength(Company.IndustryMaxLength)
            .HasDefaultValue(Company.DefaultIndustry);
        builder.Property(c => c.WebsiteUrl).HasMaxLength(Company.WebsiteUrlMaxLength);
        builder.Property(c => c.RowVersion).IsRowVersion(); // ROWVERSION — оптимістична конкурентність
        builder.ConfigureAudit();
        builder.ConfigureSoftDelete();

        // Сторінка компанії за slug; фільтрований UNIQUE — видалена компанія звільняє slug.
        builder.HasIndex(c => c.Slug).IsUnique().HasFilter(ModelConventions.NotDeletedFilter)
            .HasDatabaseName("UX_Companies_Slug");

        // 1:1 — PK профілю є водночас FK на компанію.
        builder.HasOne(c => c.Profile)
            .WithOne(p => p.Company)
            .HasForeignKey<CompanyProfile>(p => p.CompanyId)
            .OnDelete(DeleteBehavior.Cascade);

        // 1:N — відділи живуть лише в межах компанії.
        builder.HasMany(c => c.Departments)
            .WithOne(d => d.Company)
            .HasForeignKey(d => d.CompanyId)
            .OnDelete(DeleteBehavior.Cascade);

        // 1:N — NO ACTION навмисно: фізичне видалення компанії не повинно тихо знести її вакансії
        // (і це ж уникає помилки SQL Server «multiple cascade paths» через Departments).
        builder.HasMany(c => c.Vacancies)
            .WithOne(v => v.Company)
            .HasForeignKey(v => v.CompanyId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasData(ReferenceData.Companies);
    }
}
