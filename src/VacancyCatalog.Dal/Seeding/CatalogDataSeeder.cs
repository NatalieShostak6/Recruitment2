using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Dal.Seeding;

/// <summary>
/// ПРОГРАМНИЙ сідінг: вакансії та їхні навички (залежні записи) додаються після застосування міграцій.
/// Довідники (компанії, профілі, відділи, навички) на цей момент уже є — їх вставила міграція (HasData),
/// тож цілісність FK дотримано: спершу довідники, потім залежні записи.
/// <para>
/// ІДЕМПОТЕНТНІСТЬ: перед вставкою перевіряється наявність кожної вакансії за природним ключем (slug),
/// включно з м'яко видаленими. Повторний запуск нічого не дублює; якщо бракує частини записів — дозаписує їх.
/// </para>
/// </summary>
public static class CatalogDataSeeder
{
    private sealed record SeedVacancy(
        long CompanyId, long DepartmentId, string Title, string Slug, string Description,
        EmploymentType EmploymentType, WorkMode WorkMode, SeniorityLevel Seniority, string? City,
        decimal SalaryMin, decimal SalaryMax, Currency Currency, bool IsOpen, DateTime PublishedAt,
        (long SkillId, SkillLevel Level, bool Mandatory)[] Skills);

    // Ті самі дані, що в project2-vacancy-catalog/seed.sql. Порядок = Id 1..8 у свіжій базі
    // (вакансії зберігаються по одній), бо ці Id використовує локальна копія довідника в HiringDb.
    private static readonly SeedVacancy[] Vacancies =
    [
        new(1, 1, "Senior .NET Developer", "softonix-senior-dotnet-developer",
            "Розробка мікросервісів на ASP.NET Core, робота з SQL Server і RabbitMQ.",
            EmploymentType.FullTime, WorkMode.Hybrid, SeniorityLevel.Senior, "Львів", 4500, 6000, Currency.USD, true,
            new DateTime(2026, 8, 14, 9, 0, 0, DateTimeKind.Utc),
            [(1, SkillLevel.Expert, true), (2, SkillLevel.Advanced, true), (5, SkillLevel.Advanced, true),
             (4, SkillLevel.Intermediate, false), (11, SkillLevel.Intermediate, false),
             (16, SkillLevel.Advanced, true), (18, SkillLevel.Intermediate, false)]),
        new(1, 2, "Junior QA Engineer", "softonix-junior-qa-engineer",
            "Ручне тестування вебзастосунків, поступовий перехід до автоматизації на Playwright.",
            EmploymentType.FullTime, WorkMode.Onsite, SeniorityLevel.Junior, "Львів", 700, 1200, Currency.USD, true,
            new DateTime(2026, 9, 1, 10, 30, 0, DateTimeKind.Utc),
            [(15, SkillLevel.Basic, false), (16, SkillLevel.Intermediate, true), (17, SkillLevel.Intermediate, true)]),
        new(1, 3, "Product Designer", "softonix-product-designer",
            "Дизайн-системи, прототипи у Figma, тісна робота з фронтендом.",
            EmploymentType.FullTime, WorkMode.Remote, SeniorityLevel.Middle, null, 2200, 3200, Currency.USD, true,
            new DateTime(2026, 9, 5, 12, 0, 0, DateTimeKind.Utc),
            [(14, SkillLevel.Expert, true), (17, SkillLevel.Advanced, true), (16, SkillLevel.Intermediate, false)]),
        new(2, 4, "Data Engineer", "medtech-data-engineer",
            "ETL-конвеєри медичних даних, Spark, Airflow, вимоги GDPR.",
            EmploymentType.FullTime, WorkMode.Remote, SeniorityLevel.Middle, null, 3500, 5000, Currency.EUR, true,
            new DateTime(2026, 7, 22, 8, 15, 0, DateTimeKind.Utc),
            [(9, SkillLevel.Advanced, true), (10, SkillLevel.Advanced, true), (20, SkillLevel.Intermediate, true),
             (11, SkillLevel.Intermediate, false)]),
        new(2, 5, "Clinical Systems Analyst", "medtech-clinical-systems-analyst",
            "Впровадження EHR у клініках, збір вимог, стандарти HL7/FHIR.",
            EmploymentType.Contract, WorkMode.Hybrid, SeniorityLevel.Middle, "Київ", 2000, 3000, Currency.EUR, true,
            new DateTime(2026, 8, 30, 11, 0, 0, DateTimeKind.Utc),
            [(19, SkillLevel.Advanced, true), (20, SkillLevel.Advanced, true), (17, SkillLevel.Advanced, true),
             (16, SkillLevel.Advanced, true)]),
        new(3, 6, "Frontend Developer (React)", "greencity-frontend-react",
            "Дашборди енергоспоживання, React + TypeScript, робота з великими графіками.",
            EmploymentType.FullTime, WorkMode.Hybrid, SeniorityLevel.Middle, "Одеса", 2500, 3800, Currency.USD, true,
            new DateTime(2026, 9, 10, 9, 45, 0, DateTimeKind.Utc),
            [(7, SkillLevel.Advanced, true), (8, SkillLevel.Advanced, true), (16, SkillLevel.Intermediate, false)]),
        new(3, 7, "DevOps Engineer", "greencity-devops-engineer",
            "Kubernetes, GitOps, моніторинг. Є можливість менторства.",
            EmploymentType.FullTime, WorkMode.Remote, SeniorityLevel.Senior, null, 4000, 5500, Currency.USD, true,
            new DateTime(2026, 9, 12, 14, 20, 0, DateTimeKind.Utc),
            [(11, SkillLevel.Expert, true), (12, SkillLevel.Expert, true), (13, SkillLevel.Advanced, false),
             (18, SkillLevel.Advanced, false)]),
        new(3, 8, "HR Generalist", "greencity-hr-generalist",
            "Підбір, адаптація, внутрішні комунікації. ВАКАНСІЮ ЗАКРИТО.",
            EmploymentType.PartTime, WorkMode.Onsite, SeniorityLevel.Middle, "Одеса", 1200, 1800, Currency.USD, false,
            new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc),
            [(17, SkillLevel.Expert, true), (16, SkillLevel.Intermediate, false)])
    ];

    /// <returns>Кількість доданих вакансій (0 — база вже наповнена).</returns>
    public static async Task<int> SeedAsync(CatalogDbContext db, ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var existingSlugs = (await db.Vacancies.IgnoreQueryFilters()
                .Select(v => v.Slug)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var inserted = 0;
        foreach (var seed in Vacancies.Where(s => !existingSlugs.Contains(s.Slug)))
        {
            // Через доменні методи: seed-дані проходять ті самі правила, що й дані з API.
            var vacancy = new Vacancy(seed.CompanyId, seed.DepartmentId, seed.Title, seed.Slug,
                seed.Seniority, seed.EmploymentType, seed.WorkMode, seed.City, seed.Description);
            vacancy.ChangeSalary(seed.SalaryMin, seed.SalaryMax, seed.Currency);
            foreach (var (skillId, level, mandatory) in seed.Skills)
            {
                vacancy.AddSkill(skillId, level, mandatory);
            }

            vacancy.Publish(seed.PublishedAt);
            if (!seed.IsOpen)
            {
                vacancy.Close();
            }

            db.Vacancies.Add(vacancy);
            await db.SaveChangesAsync(cancellationToken); // по одній — щоб Id ішли в порядку seed-даних
            inserted++;
        }

        logger.LogInformation("Seeding finished: {Inserted} vacancies inserted, {Skipped} already present",
            inserted, Vacancies.Length - inserted);
        return inserted;
    }
}
