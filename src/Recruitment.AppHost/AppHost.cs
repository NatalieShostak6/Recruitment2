// .NET Aspire AppHost: ОДНА команда (dotnet run --project src/Recruitment.AppHost)
// піднімає SQL Server у контейнері, базу HiringDb і Recruitment.Api.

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

builder.Build().Run();
