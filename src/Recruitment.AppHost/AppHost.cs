// .NET Aspire AppHost — оркестратор платформи (лише конфігурація, бізнес-логіки тут немає).
// ОДНА команда (dotnet run --project src/Recruitment.AppHost) піднімає:
//   * контейнери SQL Server, MongoDB і Redis (кеш, Лаб. 06) з постійними томами;
//   * три мікросервіси з власними базами (Лаб. 02–04):
//       recruitment-api      — Hiring (HiringDb, ADO.NET + Dapper)                ≙ orders-api у методичці;
//       vacancy-catalog-api  — Vacancy Catalog (VacancyCatalogDb, EF Core)        ≙ catalog-api;
//       talent-profiles-api  — Talent Profiles (MongoDB talent_profiles, CQRS)    ≙ reviews-api;
//   * aggregator — Aggregator Pattern (Лаб. 05);
//   * gateway    — API Gateway на YARP, єдина точка входу http://localhost:5000 (Лаб. 05).
// Порядок запуску задають ланцюжки WaitFor: БД → сервіси → Aggregator → Gateway.
// Ім'я ресурсу (recruitment-api …) — логічне ім'я для service discovery: WithReference передає сервісу-клієнту
// змінні services__recruitment-api__http__0=…, а бази — ConnectionStrings__<ім'я бази>.

var builder = DistributedApplication.CreateBuilder(args);

// ---------- Бази даних ----------

// Паролі — параметри-секрети: значення в user secrets AppHost (Parameters:sql-password, Parameters:mongo-password)
// або вводяться в Dashboard під час першого запуску. У коді й репозиторії їх немає.
// З постійним томом пароль має бути стабільним: контейнер створює облікові записи лише при першій ініціалізації.
var sqlPassword = builder.AddParameter("sql-password", secret: true);
var mongoPassword = builder.AddParameter("mongo-password", secret: true);

// WithDataVolume: дані переживають перезапуск AppHost (без нього кожен запуск — порожні бази).
var sql = builder.AddSqlServer("sql", sqlPassword)
    .WithDataVolume();

// Ім'я ресурсу бази == ім'я рядка підключення, яке сервіс уже читає (ConnectionStrings:HiringDb),
// тому код сервісів не змінюється.
var hiringDb = sql.AddDatabase("HiringDb");               // Лаб. 02
var catalogDb = sql.AddDatabase("VacancyCatalogDb");      // Лаб. 03

var mongo = builder.AddMongoDB("mongo", password: mongoPassword)
    .WithDataVolume();
var talentProfilesDb = mongo.AddDatabase("TalentProfilesDb", databaseName: "talent_profiles"); // Лаб. 04

// ---------- Кеш (Лаб. 06) ----------

// Redis — рівень L2 дворівневого кешу (L1 — IMemoryCache у кожному процесі), спільний для всіх екземплярів, і канал
// pub/sub для інвалідації L1. Окремий контейнер; пароль Aspire генерує сам і зберігає в user secrets AppHost.
// WithDataVolume: кеш переживає перезапуск AppHost (сервіси при цьому одразу отримують «теплий» L2).
// Сервіси отримують рядок підключення через WithReference як ConnectionStrings__redis — в appsettings адреси немає.
var redis = builder.AddRedis("redis")
    .WithDataVolume();

// ---------- Мікросервіси з попередніх робіт ----------

var hiring = builder.AddDotnetProject("recruitment-api", "../Recruitment.Api/Recruitment.Api.csproj")
    .WithReference(hiringDb)
    .WaitFor(hiringDb)
    .WithReference(redis)
    .WaitFor(redis)
    // Порожню базу наповнюємо скриптами Лаб. 01 (schema -> procedures -> seed); скрипти ідемпотентні.
    .WithEnvironment("Database__ApplyScripts", "true")
    .WithHttpHealthCheck("/health")
    .WithUrl("/swagger", "Swagger UI");

var catalog = builder.AddDotnetProject("vacancy-catalog-api", "../VacancyCatalog.Api/VacancyCatalog.Api.csproj")
    .WithReference(catalogDb)
    .WaitFor(catalogDb)
    .WithReference(redis)
    .WaitFor(redis)
    // На старті: MigrateAsync() -> ідемпотентний сідінг.
    .WithEnvironment("Database__ApplyMigrations", "true")
    .WithEnvironment("Database__Seed", "true")
    // Довідник навичок і відкриті вакансії — у кеш одразу після старту, далі періодично (Лаб. 06, Частина 3.4).
    .WithEnvironment("Caching__WarmUp__Enabled", "true")
    .WithHttpHealthCheck("/health")
    .WithUrl("/swagger", "Swagger UI");

var talent = builder.AddDotnetProject("talent-profiles-api", "../TalentProfiles.WebApi/TalentProfiles.WebApi.csproj")
    .WithReference(talentProfilesDb)
    .WaitFor(talentProfilesDb)
    .WithReference(redis)
    .WaitFor(redis)
    // На старті: колекції з JSON Schema й індекси → ідемпотентний сідінг документами Лаб. 01.
    .WithEnvironment("MongoDb__InitializeDatabase", "true")
    .WithEnvironment("MongoDb__Seed", "true")
    .WithHttpHealthCheck("/health")
    .WithUrl("/swagger", "Swagger UI");

// ---------- Нові компоненти платформи ----------

// Aggregator отримує посилання на сервіси, які опитує (service discovery), і стартує, коли вони здорові.
// З Лаб. 06 він викликає їх через gRPC (https://<ім'я ресурсу>, HTTP/2) і кешує агреговані відповіді в Redis.
var aggregator = builder.AddDotnetProject("aggregator", "../Recruitment.Aggregator/Recruitment.Aggregator.csproj")
    .WithReference(hiring).WithReference(catalog).WithReference(talent)
    .WaitFor(hiring).WaitFor(catalog).WaitFor(talent)
    .WithReference(redis)
    .WaitFor(redis)
    .WithHttpHealthCheck("/health")
    .WithUrl("/swagger", "Swagger UI");

// Gateway — фіксований порт 5000 (endpoint "http" з launchSettings), посилання на всі сервіси й Aggregator.
builder.AddDotnetProject("gateway", "../Recruitment.ApiGateway/Recruitment.ApiGateway.csproj")
    .WithEndpoint("http", endpoint => endpoint.Port = 5000)
    .WithExternalHttpEndpoints()
    .WithReference(hiring).WithReference(catalog).WithReference(talent)
    .WithReference(aggregator)
    .WaitFor(aggregator)
    .WithHttpHealthCheck("/health")
    .WithUrl("/", "Gateway routes");

builder.Build().Run();
