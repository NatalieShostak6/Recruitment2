// .NET Aspire AppHost: ОДНА команда (dotnet run --project src/Recruitment.AppHost)
// піднімає SQL Server у контейнері, дві бази й обидва мікросервіси:
//   * recruitment-api      — контекст Hiring (HiringDb), Лаб. 02: ADO.NET + Dapper;
//   * vacancy-catalog-api  — контекст Vacancy Catalog (VacancyCatalogDb), Лаб. 03: EF Core Code-First.

var builder = DistributedApplication.CreateBuilder(args);

// SQL Server у Docker-контейнері. Пароль sa Aspire генерує сам і зберігає в user secrets AppHost.
var sql = builder.AddSqlServer("sql");

// Ім'я ресурсу бази == ім'я рядка підключення в API (ConnectionStrings:HiringDb),
// тому код API не змінюється: Aspire просто передає ConnectionStrings__HiringDb.
var hiringDb = sql.AddDatabase("HiringDb");

builder.AddDotnetProject("recruitment-api", "../Recruitment.Api/Recruitment.Api.csproj")
    .WithReference(hiringDb)
    .WaitFor(hiringDb)
    // Порожню базу в контейнері наповнюємо скриптами Лаб. 01 (schema -> procedures -> seed).
    .WithEnvironment("Database__ApplyScripts", "true")
    // Посилання в Dashboard ведуть одразу на Swagger UI.
    .WithUrl("/swagger", "Swagger UI");

// Лаб. 03: схему VacancyCatalogDb створюють міграції EF Core, а не скрипти.
var catalogDb = sql.AddDatabase("VacancyCatalogDb");

builder.AddDotnetProject("vacancy-catalog-api", "../VacancyCatalog.Api/VacancyCatalog.Api.csproj")
    .WithReference(catalogDb)
    .WaitFor(catalogDb)
    // На старті: MigrateAsync() -> ідемпотентний сідінг.
    .WithEnvironment("Database__ApplyMigrations", "true")
    .WithEnvironment("Database__Seed", "true")
    .WithUrl("/swagger", "Swagger UI");

builder.Build().Run();
