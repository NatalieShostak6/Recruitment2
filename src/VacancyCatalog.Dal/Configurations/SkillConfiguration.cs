using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VacancyCatalog.Dal.Seeding;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal.Configurations;

public sealed class SkillConfiguration : IEntityTypeConfiguration<Skill>
{
    public void Configure(EntityTypeBuilder<Skill> builder)
    {
        builder.ToTable("Skills", t =>
            t.HasCheckConstraint("CK_Skills_Category", ModelConventions.InEnum<SkillCategory>("Category")));

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Name).IsRequired().HasMaxLength(Skill.NameMaxLength);
        builder.Property(s => s.Category).HasEnumColumn(40, SkillCategory.Technical);
        builder.Property(s => s.CreatedAt).HasColumnType("datetime2(3)")
            .HasDefaultValueSql(ModelConventions.UtcNowSql);

        // Правило довідника: назва унікальна (щоб не з'явились "C#" і "c#" — колація БД нечутлива до регістру).
        builder.HasIndex(s => s.Name).IsUnique().HasDatabaseName("UX_Skills_Name");

        // Статичний сідінг довідника з фіксованими Id.
        builder.HasData(ReferenceData.Skills);
    }
}
