using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal.Configurations;

/// <summary>Проміжна сутність M:N із власними полями (RequiredLevel, IsMandatory, AddedAt).</summary>
public sealed class VacancySkillConfiguration : IEntityTypeConfiguration<VacancySkill>
{
    public void Configure(EntityTypeBuilder<VacancySkill> builder)
    {
        builder.ToTable("VacancySkills", t =>
            t.HasCheckConstraint("CK_VacancySkills_Level", ModelConventions.InEnum<SkillLevel>("RequiredLevel")));

        builder.HasKey(vs => new { vs.VacancyId, vs.SkillId }); // складений ключ

        builder.Property(vs => vs.RequiredLevel).HasEnumColumn(20, SkillLevel.Intermediate);
        builder.Property(vs => vs.IsMandatory).HasDefaultValue(true).ValueGeneratedNever();
        builder.Property(vs => vs.AddedAt).HasColumnType("datetime2(3)")
            .HasDefaultValueSql(ModelConventions.UtcNowSql);

        builder.HasOne(vs => vs.Vacancy)
            .WithMany(v => v.Skills)
            .HasForeignKey(vs => vs.VacancyId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(vs => vs.Skill)
            .WithMany(s => s.VacancySkills)
            .HasForeignKey(vs => vs.SkillId)
            .OnDelete(DeleteBehavior.NoAction); // навичку, яку вимагає вакансія, видалити не можна

        // Зворотний бік M:N: «які вакансії вимагають навичку X рівня Advanced».
        // Кластеризований PK (VacancyId, SkillId) цьому запиту не допомагає; VacancyId і так
        // входить у некластеризований індекс як ключ кластеризації.
        builder.HasIndex(vs => new { vs.SkillId, vs.RequiredLevel })
            .IncludeProperties(vs => vs.IsMandatory)
            .HasDatabaseName("IX_VacancySkills_Skill_Level");
    }
}
