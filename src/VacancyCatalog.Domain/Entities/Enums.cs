namespace VacancyCatalog.Domain.Entities;

// У БД зберігаються як рядки (HasConversion<string>) з CHECK-обмеженням на допустимі значення —
// так само, як NVARCHAR + CHECK у схемі Лаб. 01. Порядок членів має значення: він задає
// «більше/менше» для рівнів (SeniorityLevel, SkillLevel).

public enum EmploymentType { FullTime, PartTime, Contract, Internship }

public enum WorkMode { Onsite, Hybrid, Remote }

public enum SeniorityLevel { Intern, Junior, Middle, Senior, Lead }

public enum Currency { USD, EUR, UAH }

public enum SkillCategory { Technical, Tool, Language, Soft, Domain }

public enum SkillLevel { Basic, Intermediate, Advanced, Expert }
