using System.ComponentModel.DataAnnotations;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Bll.Dtos;

public sealed class SkillDto
{
    public long Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public SkillCategory Category { get; init; }
}

public sealed class CreateSkillDto
{
    [Required, StringLength(Skill.NameMaxLength, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    public SkillCategory Category { get; init; } = SkillCategory.Technical;
}

/// <summary>Параметри GET /api/skills/{id}/vacancies — фільтри за власними полями зв'язку M:N.</summary>
public sealed class SkillVacanciesQuery
{
    /// <summary>Мінімальний вимогований рівень (Basic &lt; Intermediate &lt; Advanced &lt; Expert).</summary>
    public SkillLevel? MinLevel { get; init; }

    /// <summary>Лише вакансії, де навичка обов'язкова.</summary>
    public bool MandatoryOnly { get; init; }

    /// <summary>Лише відкриті вакансії (за замовчуванням true).</summary>
    public bool OpenOnly { get; init; } = true;

    /// <summary>Навичку додано до вакансії не раніше цієї дати (UTC).</summary>
    public DateTime? AddedSince { get; init; }
}

/// <summary>Вакансія, що вимагає навичку, — рядок вибірки через проміжну сутність VacancySkill.</summary>
public sealed class VacancySkillMatchDto
{
    public long VacancyId { get; init; }
    public string VacancyTitle { get; init; } = string.Empty;
    public string CompanyName { get; init; } = string.Empty;
    public SeniorityLevel SeniorityLevel { get; init; }
    public bool IsOpen { get; init; }
    public string SkillName { get; init; } = string.Empty;
    public SkillLevel RequiredLevel { get; init; }
    public bool IsMandatory { get; init; }
    public DateTime AddedAt { get; init; }
}
