using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Domain.ReadModels;

/// <summary>
/// Рядок результату запиту «які вакансії вимагають навичку X» — проєкція LINQ to Entities
/// через проміжну сутність VacancySkill (обидва боки M:N + її власні поля).
/// </summary>
public sealed record VacancySkillMatch(
    long VacancyId,
    string VacancyTitle,
    string CompanyName,
    SeniorityLevel SeniorityLevel,
    bool IsOpen,
    string SkillName,
    SkillLevel RequiredLevel,
    bool IsMandatory,
    DateTime AddedAt);
