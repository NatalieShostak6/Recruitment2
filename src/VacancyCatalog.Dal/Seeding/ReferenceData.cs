using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal.Seeding;

/// <summary>
/// МОДЕЛЬНИЙ (статичний) сідінг: довідники з фіксованими Id, що потрапляють у міграцію через HasData.
/// Дані ті самі, що в project2-vacancy-catalog/seed.sql з Лаб. 01. Значення детерміновані
/// (жодного DateTime.UtcNow), інакше кожна нова міграція «бачила б» зміни в seed-даних.
/// Залежні записи (вакансії, їхні навички) додає програмний сідер <see cref="CatalogDataSeeder"/>.
/// </summary>
internal static class ReferenceData
{
    public static readonly DateTime SeededAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static object[] Companies =>
    [
        new { Id = 1L, Name = "Softonix", Slug = "softonix", Industry = "IT Outsourcing", WebsiteUrl = "https://softonix.example", CreatedAt = SeededAt, IsDeleted = false },
        new { Id = 2L, Name = "MedTech UA", Slug = "medtech-ua", Industry = "HealthTech", WebsiteUrl = "https://medtech.example", CreatedAt = SeededAt, IsDeleted = false },
        new { Id = 3L, Name = "GreenCity Tech", Slug = "greencity-tech", Industry = "GreenTech", WebsiteUrl = "https://greencity.example", CreatedAt = SeededAt, IsDeleted = false }
    ];

    public static object[] CompanyProfiles =>
    [
        new { CompanyId = 1L, About = "Продуктова та аутсорс-розробка на .NET і React. Офіси у Львові та Варшаві.", FoundedYear = (short?)2014, EmployeeCount = (int?)180, LogoUrl = "/logos/softonix.svg", CreatedAt = SeededAt },
        new { CompanyId = 2L, About = "Інформаційні системи для клінік: EHR, лабораторні модулі, телемедицина.", FoundedYear = (short?)2018, EmployeeCount = (int?)95, LogoUrl = "/logos/medtech.svg", CreatedAt = SeededAt },
        new { CompanyId = 3L, About = "Платформи моніторингу енергоспоживання для муніципалітетів.", FoundedYear = (short?)2021, EmployeeCount = (int?)40, LogoUrl = "/logos/greencity.svg", CreatedAt = SeededAt }
    ];

    public static object[] Departments =>
    [
        Department(1, 1, "Backend", "SX-BE"),
        Department(2, 1, "Quality", "SX-QA"),
        Department(3, 1, "Design", "SX-DS"),
        Department(4, 2, "Data Platform", "MT-DP"),
        Department(5, 2, "Implementation", "MT-IM"),
        Department(6, 3, "Web", "GC-WB"),
        Department(7, 3, "Platform", "GC-PL"),
        Department(8, 3, "People", "GC-HR")
    ];

    public static object[] Skills =>
    [
        Skill(1, "C#", SkillCategory.Technical),
        Skill(2, "ASP.NET Core", SkillCategory.Technical),
        Skill(3, "Entity Framework", SkillCategory.Technical),
        Skill(4, "Dapper", SkillCategory.Technical),
        Skill(5, "SQL Server", SkillCategory.Technical),
        Skill(6, "MongoDB", SkillCategory.Technical),
        Skill(7, "React", SkillCategory.Technical),
        Skill(8, "TypeScript", SkillCategory.Technical),
        Skill(9, "Python", SkillCategory.Technical),
        Skill(10, "Apache Spark", SkillCategory.Technical),
        Skill(11, "Docker", SkillCategory.Tool),
        Skill(12, "Kubernetes", SkillCategory.Tool),
        Skill(13, "Azure DevOps", SkillCategory.Tool),
        Skill(14, "Figma", SkillCategory.Tool),
        Skill(15, "Playwright", SkillCategory.Tool),
        Skill(16, "English B2+", SkillCategory.Language),
        Skill(17, "Комунікація", SkillCategory.Soft),
        Skill(18, "Менторство", SkillCategory.Soft),
        Skill(19, "HL7 / FHIR", SkillCategory.Domain),
        Skill(20, "GDPR", SkillCategory.Domain)
    ];

    private static object Department(long id, long companyId, string name, string costCenter) =>
        new { Id = id, CompanyId = companyId, Name = name, CostCenter = costCenter, CreatedAt = SeededAt, IsDeleted = false };

    private static object Skill(long id, string name, SkillCategory category) =>
        new { Id = id, Name = name, Category = category, CreatedAt = SeededAt };
}
