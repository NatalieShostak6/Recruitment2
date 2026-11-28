using VacancyCatalog.Domain.Common;

namespace VacancyCatalog.Domain.Entities;

/// <summary>Навичка з довідника (таблиця Skills). Назва унікальна.</summary>
public class Skill
{
    public const int NameMaxLength = 80;

    private readonly List<VacancySkill> _vacancySkills = [];

    private Skill() { } // для EF Core

    public Skill(string name, SkillCategory category = SkillCategory.Technical)
    {
        Name = Guard.Text(name, nameof(Name), NameMaxLength);
        Category = category;
    }

    public long Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public SkillCategory Category { get; private set; }
    public DateTime CreatedAt { get; private set; }

    /// <summary>Зворотний бік M:N: вакансії, що вимагають цю навичку (через проміжну сутність).</summary>
    public IReadOnlyCollection<VacancySkill> VacancySkills => _vacancySkills;
}
