namespace VacancyCatalog.Domain.Entities;

/// <summary>
/// Проміжна сутність M:N «вакансія ↔ навичка» (таблиця VacancySkills) з ВЛАСНИМИ полями зв'язку:
/// RequiredLevel, IsMandatory, AddedAt. Автоматичне M:N в EF Core (skip-навігації) такі поля
/// зберегти не дозволило б, тому зв'язок описано окремим класом зі складеним ключем (VacancyId, SkillId).
/// </summary>
public class VacancySkill
{
    private VacancySkill() { } // для EF Core

    internal VacancySkill(Vacancy vacancy, long skillId, SkillLevel requiredLevel, bool isMandatory)
    {
        Vacancy = vacancy;
        VacancyId = vacancy.Id;
        SkillId = skillId;
        ChangeRequirement(requiredLevel, isMandatory);
    }

    public long VacancyId { get; private set; }
    public Vacancy Vacancy { get; private set; } = null!;
    public long SkillId { get; private set; }
    public Skill Skill { get; private set; } = null!;
    public SkillLevel RequiredLevel { get; private set; }
    public bool IsMandatory { get; private set; }

    /// <summary>Коли навичку додано до вакансії. Значення за замовчуванням ставить БД (SYSUTCDATETIME()).</summary>
    public DateTime AddedAt { get; private set; }

    public void ChangeRequirement(SkillLevel requiredLevel, bool isMandatory)
    {
        RequiredLevel = requiredLevel;
        IsMandatory = isMandatory;
    }
}
