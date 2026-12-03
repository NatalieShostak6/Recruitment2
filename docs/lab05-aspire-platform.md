# Recruitment — мікросервісна платформа на .NET Aspire (Практичне заняття №5)

**Тема:** побудова мікросервісної платформи з використанням .NET Aspire, OpenTelemetry для трасування та Serilog для структурованого логування.

**Що це:** три мікросервіси з Лаб. 02–04 об'єднано в одну платформу. Нові компоненти платформи:

* **ServiceDefaults** — спільні Serilog, OpenTelemetry, CorrelationId, health checks і service discovery;
* **API Gateway** на YARP — єдина точка входу `http://localhost:5000`;
* **Aggregator** — збирає картку заявки з трьох сервісів паралельно й повертає часткову відповідь, якщо якийсь сервіс недоступний.

Усе разом із контейнерами SQL Server і MongoDB запускається однією командою через AppHost. В Aspire Dashboard один запит простежується через усі сервіси: за TraceId і за CorrelationId.

> Попередні роботи в тому самому рішенні:
> Лаб. 01 — [docs/lab01-databases.md](lab01-databases.md);
> Лаб. 02 (Hiring API, ADO.NET + Dapper) — [docs/lab02-hiring-api.md](lab02-hiring-api.md);
> Лаб. 03 (Vacancy Catalog API, EF Core) — [docs/lab03-vacancy-catalog.md](lab03-vacancy-catalog.md);
> Лаб. 04 (Talent Profiles API, Clean Architecture + CQRS + MongoDB) — [docs/lab04-talent-profiles.md](lab04-talent-profiles.md).

---

## Зміст

1. [Швидкий старт](#1-швидкий-старт)
2. [Архітектура платформи](#2-архітектура-платформи)
3. [Частина 1. Структура рішення, залежності, пакети](#3-частина-1-структура-рішення-залежності-пакети)
4. [Частина 2. AppHost — оркестрація](#4-частина-2-apphost--оркестрація)
5. [Частина 3. Інтеграція наявних мікросервісів](#5-частина-3-інтеграція-наявних-мікросервісів)
6. [Частина 4. ServiceDefaults](#6-частина-4-servicedefaults)
7. [Частина 5. API Gateway на YARP](#7-частина-5-api-gateway-на-yarp)
8. [Частина 6. Aggregator](#8-частина-6-aggregator)
9. [Частина 7. Тестування та моніторинг](#9-частина-7-тестування-та-моніторинг)
10. [Автоматичні тести](#10-автоматичні-тести)
11. [Що здається](#11-що-здається)
12. [Робота з Git](#12-робота-з-git)
13. [Відповідність критеріям приймання](#13-відповідність-критеріям-приймання)
14. [Відповіді на контрольні питання](#14-відповіді-на-контрольні-питання)

---

## 1. Швидкий старт

### 1.1. Вимоги

| Що | Версія | Перевірка |
|---|---|---|
| .NET SDK | 10.0 | `dotnet --list-sdks` |
| Docker Desktop | запущений **заздалегідь** | `docker info` |
| Довірений dev-сертифікат HTTPS | — | `dotnet dev-certs https --trust` (один раз) |
| Git Bash і curl | будь-які | для [scripts/demo-lab05.sh](../scripts/demo-lab05.sh) |

### 1.2. Паролі баз даних (один раз)

Паролі SQL Server і MongoDB — це **параметри-секрети** AppHost (`sql-password`, `mongo-password`). У коді й у репозиторії їх немає. Задайте їх у user secrets AppHost:

```bash
dotnet user-secrets set "Parameters:sql-password"   "<складний пароль: A-z, 0-9, символ, ≥ 8>" --project src/Recruitment.AppHost
dotnet user-secrets set "Parameters:mongo-password" "<пароль>"                                  --project src/Recruitment.AppHost
```

Якщо цього не зробити, Dashboard під час першого запуску сам попросить ввести значення. Пароль має лишатися тим самим між запусками. Дані зберігаються в постійних томах (`WithDataVolume`), а облікові записи контейнер створює лише під час першої ініціалізації тому.

### 1.3. Запуск однією командою

```bash
git clone https://github.com/NatalieShostak6/Recruitment2.git
cd Recruitment2
git checkout lab-05
dotnet run --project src/Recruitment.AppHost
```

У консолі з'явиться посилання на **Aspire Dashboard** (`https://localhost:17121/login?t=…`). Ресурси стартують у такому порядку:

1. `sql`, `mongo`;
2. бази `HiringDb`, `VacancyCatalogDb`, `TalentProfilesDb`;
3. `recruitment-api`, `vacancy-catalog-api`, `talent-profiles-api`;
4. `aggregator`;
5. `gateway`.

Кожен ресурс чекає, поки попередні стануть *Healthy*. На тестовій машині повторний старт (тома вже наповнені) зайняв близько 30 с, від команди до першої успішної картки через Gateway.

Точка входу для клієнта — **`http://localhost:5000`** (Gateway). `GET /` повертає перелік маршрутів.

### 1.4. Демонстрація

```bash
bash scripts/demo-lab05.sh            # маршрути, GET до кожного сервісу, POST/PUT/DELETE, агрегація, 404, обхід Gateway
# зупинити talent-profiles-api в Dashboard (кнопка Stop), потім:
bash scripts/demo-lab05.sh partial    # часткова відповідь Aggregator
```

Справжній вивід обох режимів лежить у [docs/lab05/demo-output.txt](lab05/demo-output.txt) і [docs/lab05/partial-output.txt](lab05/partial-output.txt).

### 1.5. Тести

```bash
dotnet test     # 210 тестів: 35 (Лаб. 02) + 60 (Лаб. 03) + 93 (Лаб. 04) + 22 (платформа Лаб. 05); потрібен Docker (Testcontainers)
```

---

## 2. Архітектура платформи

```mermaid
flowchart TB
    client([Клієнт]) -->|http://localhost:5000| gw["gateway<br/>YARP · генерує X-Correlation-Id"]
    gw -->|/api/aggregator/**| agg["aggregator<br/>Task.WhenAll"]
    gw -->|/api/candidates/**, /api/applications/**,<br/>/api/hiring/vacancies/**| hiring
    gw -->|/api/vacancies/**, /api/companies/**, /api/skills/**| catalog
    gw -->|/api/resumes/**, /api/interview-notes/**| talent
    agg -.->|HiringClient| hiring
    agg -.->|CatalogClient| catalog
    agg -.->|TalentProfilesClient| talent
    hiring["recruitment-api<br/>Лаб. 02 · Hiring<br/>ADO.NET + Dapper"] --> hdb[(SQL Server<br/>HiringDb)]
    catalog["vacancy-catalog-api<br/>Лаб. 03 · Vacancy Catalog<br/>EF Core"] --> cdb[(SQL Server<br/>VacancyCatalogDb)]
    talent["talent-profiles-api<br/>Лаб. 04 · Talent Profiles<br/>Clean Architecture + CQRS"] --> mdb[(MongoDB<br/>talent_profiles)]
    subgraph observability [Aspire Dashboard]
      otlp[Traces · Structured logs · Metrics]
    end
    gw & agg & hiring & catalog & talent -. OTLP .-> otlp
```

Методичка називає сервіси orders/catalog/reviews. У темі «Recruitment» їм відповідають такі сервіси:

| У методичці | Тут (ім'я ресурсу = логічне ім'я для service discovery) | Лаб. | Дані |
|---|---|---|---|
| `orders-api` (Замовлення) | **`recruitment-api`** — заявки кандидатів, етапи, офери, найм | 02 | SQL Server `HiringDb`, ADO.NET + Dapper |
| `catalog-api` (Каталог) | **`vacancy-catalog-api`** — компанії, вакансії, навички | 03 | SQL Server `VacancyCatalogDb`, EF Core |
| `reviews-api` (Відгуки) | **`talent-profiles-api`** — резюме й нотатки співбесід («відгуки» інтерв'юерів) | 04 | MongoDB `talent_profiles` |
| «повна картка замовлення» | **картка заявки**: заявка + кандидат + актуальна вакансія + співбесіди + резюме + збіг навичок | 05 | — |

Сервіси не мають прямих залежностей один від одного. Ідентифікатори узгоджені з Лаб. 01: `VacancyId` у HiringDb збігається з Id у VacancyCatalogDb, а `applicationId` нотаток у MongoDB — з Id заявок у HiringDb. Саме тому Aggregator може поєднати дані трьох баз.

---

## 3. Частина 1. Структура рішення, залежності, пакети

Рішення [Recruitment.sln](../Recruitment.sln) вже мало AppHost і ServiceDefaults з Лаб. 02–04. Тепер у ньому також є Gateway, Aggregator і тести платформи. Попередні роботи жили в `src/`, тому структуру збережено: папка `src/` відіграє роль `Services/` з методички.

```
src/
  Recruitment.AppHost/          оркестратор (лише конфігурація, без бізнес-логіки)
  Recruitment.ServiceDefaults/  спільні налаштування: Serilog, OpenTelemetry, CorrelationId, health checks
  Recruitment.ApiGateway/       НОВИЙ: YARP-шлюз
  Recruitment.Aggregator/       НОВИЙ: Aggregator Pattern (Web API з контролерами)
  Recruitment.Api/ (+ Bll, Dal, Domain)                          Лаб. 02  → recruitment-api
  VacancyCatalog.Api/ (+ Bll, Dal, Domain)                       Лаб. 03  → vacancy-catalog-api
  TalentProfiles.WebApi/ (+ Application, Infrastructure, Domain) Лаб. 04  → talent-profiles-api
tests/
  Recruitment.Platform.Tests/   НОВИЙ: тести платформи (§10)
  Recruitment.Tests/, VacancyCatalog.Tests/, TalentProfiles.Tests/
```

**Залежності односпрямовані.** [AppHost](../src/Recruitment.AppHost/Recruitment.AppHost.csproj) посилається на всі п'ять запускних проєктів (`ReferenceOutputAssembly="false"`: їх треба лише збирати й запускати, а не підключати як бібліотеки). Кожен сервіс, Gateway і Aggregator посилаються тільки на ServiceDefaults. Про AppHost жоден сервіс не знає. Адреси інших сервісів ніде не прописані: Gateway і Aggregator звертаються до них за логічними іменами (`https+http://recruitment-api`).

**Пакети:**

| Проєкт | Пакети |
|---|---|
| AppHost | `Aspire.Hosting.AppHost`, `Aspire.Hosting.Dotnet`, `Aspire.Hosting.SqlServer`, `Aspire.Hosting.MongoDB` (17.0.0) |
| ServiceDefaults | `Serilog.AspNetCore`, `Serilog.Enrichers.Environment`, `Serilog.Enrichers.Thread`, `Serilog.Formatting.Compact`; `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `.Extensions.Hosting`, `.Instrumentation.AspNetCore`, `.Instrumentation.Http`, `.Instrumentation.Runtime`, `.Instrumentation.SqlClient` (усі OpenTelemetry — 1.21.0, одна версія); з шаблону — `Microsoft.Extensions.ServiceDiscovery`, `Microsoft.Extensions.Http.Resilience` |
| ApiGateway | `Yarp.ReverseProxy` 2.3.0, `Microsoft.Extensions.ServiceDiscovery.Yarp` 10.10.0 |
| Aggregator | `Swashbuckle.AspNetCore` (HTTP-клієнти, resilience й service discovery приходять з ServiceDefaults) |
| Мікросервіси Лаб. 02–04 | нових пакетів немає, лише посилання на ServiceDefaults |

**MongoDB-трасування без додаткового пакета.** Методичка пропонує `MongoDB.Driver.Core.Extensions.DiagnosticSources` і `DiagnosticsActivityEventSubscriber`, але цей пакет потрібен для драйвера 2.x. Лаб. 04 використовує **MongoDB.Driver 3.14**, у якому OpenTelemetry-інструментація вбудована (ActivitySource `MongoDB.Driver`, атрибути `db.system.name`, `db.query.text`). Тож ServiceDefaults достатньо викликати `AddSource("MongoDB.Driver")`, а Infrastructure Лаб. 04 змінювати не треба. Тест [DatabaseTracingTests](../tests/Recruitment.Platform.Tests/ServiceDefaults/DatabaseTracingTests.cs) перевіряє це на справжньому MongoDB (§10).

**Контрольна точка:** `dotnet build Recruitment.sln` проходить без помилок і без попереджень.

---

## 4. Частина 2. AppHost — оркестрація

[AppHost.cs](../src/Recruitment.AppHost/AppHost.cs):

```csharp
var sqlPassword   = builder.AddParameter("sql-password", secret: true);
var mongoPassword = builder.AddParameter("mongo-password", secret: true);

var sql = builder.AddSqlServer("sql", sqlPassword).WithDataVolume();
var hiringDb  = sql.AddDatabase("HiringDb");                 // Лаб. 02
var catalogDb = sql.AddDatabase("VacancyCatalogDb");         // Лаб. 03
var mongo = builder.AddMongoDB("mongo", password: mongoPassword).WithDataVolume();
var talentProfilesDb = mongo.AddDatabase("TalentProfilesDb", databaseName: "talent_profiles"); // Лаб. 04

var hiring  = builder.AddDotnetProject("recruitment-api", "../Recruitment.Api/Recruitment.Api.csproj")
    .WithReference(hiringDb).WaitFor(hiringDb).WithHttpHealthCheck("/health") …;
var catalog = …("vacancy-catalog-api", …).WithReference(catalogDb).WaitFor(catalogDb) …;
var talent  = …("talent-profiles-api", …).WithReference(talentProfilesDb).WaitFor(talentProfilesDb) …;

var aggregator = builder.AddDotnetProject("aggregator", "../Recruitment.Aggregator/Recruitment.Aggregator.csproj")
    .WithReference(hiring).WithReference(catalog).WithReference(talent)
    .WaitFor(hiring).WaitFor(catalog).WaitFor(talent) …;

builder.AddDotnetProject("gateway", "../Recruitment.ApiGateway/Recruitment.ApiGateway.csproj")
    .WithEndpoint("http", endpoint => endpoint.Port = 5000)    // фіксований порт
    .WithExternalHttpEndpoints()
    .WithReference(hiring).WithReference(catalog).WithReference(talent).WithReference(aggregator)
    .WaitFor(aggregator) …;
```

* **Aspire 17:** `AddDotnetProject(name, path)` замінив `AddProject<Projects.X>()` з методички. Суть та сама.
* **Рядки підключення.** Імена баз (`HiringDb`, `VacancyCatalogDb`, `TalentProfilesDb`) збігаються з іменами рядків підключення, які сервіси читали ще в Лаб. 02–04. Aspire передає їх як `ConnectionStrings__HiringDb` тощо, тож код сервісів не змінився. Резервні рядки для запуску без Aspire лишилися в `appsettings*.json` кожного сервісу.
* **Ініціалізація баз** — механізмами попередніх робіт, які вмикають змінні оточення з AppHost:
  * HiringDb — скрипти Лаб. 01;
  * VacancyCatalogDb — міграції EF Core і сідінг;
  * MongoDB — колекції з JSON Schema, індекси й сідінг.

  Усі три механізми ідемпотентні, тому повторний запуск на наповненому томі безпечний.
* **Тома.** `WithDataVolume()` зберігає дані між запусками. Перевірка: після видалення контейнерів і нового старту кандидат 1 мав той самий `createdAt` (`2026-11-28T21:31:44.167`), тобто дані не створювалися заново.
* **Health checks.** `WithHttpHealthCheck("/health")` у кожного проєкту: Dashboard показує стан *Healthy*, а `WaitFor` чекає саме здорового стану.
* **Перезапуск.** У режимі розробки Aspire не має політики автоматичного перезапуску: сервіс, що впав, запускають кнопкою в Dashboard (політики перезапуску — Лаб. 10, Kubernetes).
* **WithReplicas.** Додаткове завдання не вмикалося свідомо. Кожен із трьох сервісів на старті мігрує й наповнює свою базу, і дві репліки робили б це одночасно. Політику балансування для кластера каталогу (`RoundRobin`) налаштовано в Gateway (§7.1).

**Контрольна точка:** після `dotnet run --project src/Recruitment.AppHost` у Dashboard усі ресурси мають стан *Running* / *Healthy*: контейнери `sql` і `mongo`, три бази, три сервіси, `aggregator` і `gateway`.

---

## 5. Частина 3. Інтеграція наявних мікросервісів

**У коді сервісів Лаб. 02–04 змінено лише `Program.cs` і конфігурацію логування.** Шари BLL/DAL/Domain/Application/Infrastructure не змінено (`git diff --stat main..lab-05`):

```
 src/Recruitment.Api/Program.cs                              |  7 ++--
 src/Recruitment.Api/appsettings.json, appsettings.Development.json
 src/Recruitment.Api/Infrastructure/CorrelationIdMiddleware.cs          (видалено)
 src/VacancyCatalog.Api/Program.cs                           | 20 +++--------
 src/VacancyCatalog.Api/appsettings.json
 src/VacancyCatalog.Api/Infrastructure/CorrelationIdMiddleware.cs       (видалено)
 src/TalentProfiles.WebApi/Program.cs                        | 19 +++-------
 src/TalentProfiles.WebApi/appsettings.json
 src/TalentProfiles.WebApi/Http/CorrelationIdMiddleware.cs              (видалено)
 10 files changed, 38 insertions(+), 203 deletions(-)
```

Що саме змінилося:

* **3.1. ServiceDefaults.** `builder.AddServiceDefaults()` і `app.MapDefaultEndpoints()` (`/health`, `/alive`) були в сервісах ще з попередніх робіт. Змінилося інше:
  * власна конфігурація Serilog Лаб. 03–04 (`ClearProviders` + `AddSerilog` + `UseSerilogRequestLogging`) і `AddSimpleConsole` Лаб. 02 дублювали ServiceDefaults, тож їх **видалено**;
  * три однакові локальні `CorrelationIdMiddleware` замінено **спільним** з ServiceDefaults. У `Program.cs` змінився лише `using`: рядок `app.UseMiddleware<CorrelationIdMiddleware>()` лишився тим самим, ProblemDetails так само отримують `correlationId`.
* **3.2. Бази даних.** Рядки підключення читаються стандартно: `GetConnectionString("HiringDb")` / `("VacancyCatalogDb")` / `("TalentProfilesDb")`. Резервні рядки лишилися в `appsettings.json`.
* **3.3. Бізнес-події** сервіси логували ще з попередніх робіт структурованими властивостями:
  * `Application {ApplicationId}: {PreviousStatus} -> {CurrentStatus}`, `Candidate {CandidateId} created` (Лаб. 02);
  * `Vacancy {VacancyId} published`, `Company {CompanyId} ({Slug}) created` (Лаб. 03);
  * `Handled {RequestName} in {ElapsedMs} ms` з pipeline MediatR (Лаб. 04; персональні дані не логуються).

  Тепер до кожного такого запису автоматично додаються ServiceName, CorrelationId, TraceId і SpanId. Власні spans через Activity API створює Aggregator (§8.2): так бізнес-операцію видно в trace, а код сервісів лишається незмінним, як вимагає контрольна точка.
* **3.4. Ендпоінти** вже мали префікс `/api/{domain}`, коректні HTTP-методи, Swagger і ProblemDetails (400/404/409/500). Єдиний збіг імен: `/api/vacancies` є і в Hiring (локальна копія довідника), і в каталозі. Gateway розводить їх маршрутом із transform (§7.1).
* **Конфігурація логування** ([приклад](../src/VacancyCatalog.Api/appsettings.json)). У розділі `Serilog` сервісів лишилося тільки специфічне для сервісу: File sink і точкові рівні. Наприклад, `Microsoft.EntityFrameworkCore.Database.Command: Information` (SQL у Development, Лаб. 03) чи `MongoDB.Command: Debug` (Лаб. 04).

**Контрольна точка:** diff не містить змін бізнес-логіки. Усі старі тести (35 + 60 + 93) проходять без змін.

---

## 6. Частина 4. ServiceDefaults

[Extensions.cs](../src/Recruitment.ServiceDefaults/Extensions.cs) · [CorrelationIdMiddleware.cs](../src/Recruitment.ServiceDefaults/Correlation/CorrelationIdMiddleware.cs) · [CorrelationIdHandler.cs](../src/Recruitment.ServiceDefaults/Correlation/CorrelationIdHandler.cs) · [ActivityEnricher.cs](../src/Recruitment.ServiceDefaults/Logging/ActivityEnricher.cs)

```csharp
public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
{
    builder.AddSerilogLogging();            // 4.1
    builder.ConfigureOpenTelemetry();       // 4.3
    builder.AddDefaultHealthChecks();
    builder.Services.AddServiceDiscovery();
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddTransient<CorrelationIdHandler>();
    builder.Services.ConfigureHttpClientDefaults(http =>
    {
        http.AddStandardResilienceHandler();
        http.AddServiceDiscovery();
        http.AddHttpMessageHandler<CorrelationIdHandler>();   // 4.2
    });
    return builder;
}
```

### 6.1. Serilog — структуровані логи

* Serilog — основний провайдер. Стандартні провайдери (`ClearProviders`) прибрано, щоб вивід не дублювався. Записи йдуть далі через `writeToProviders: true` у провайдер OpenTelemetry, а звідти по OTLP — у вкладку **Structured logs** Dashboard. Тому в Dashboard можна шукати за властивостями: `CorrelationId`, `ApplicationId`, `ServiceName` тощо.
* Enrichers:
  * `ServiceName` — ім'я ресурсу Aspire з `OTEL_SERVICE_NAME`;
  * `Environment`;
  * `MachineName`, `ThreadId`;
  * `TraceId`, `SpanId` — власний [ActivityEnricher](../src/Recruitment.ServiceDefaults/Logging/ActivityEnricher.cs);
  * `CorrelationId`, `UserId`, `RequestPath` — через `LogContext` з middleware.
* Рівні: **Debug у Development, Information у Production**. Шумна інфраструктура обмежена до Warning: `Microsoft.AspNetCore`, `Microsoft.EntityFrameworkCore`, `System.Net.Http.HttpClient`, `Polly`, `MongoDB`. Розділ `Serilog` в appsettings сервісу може перевизначити будь-який рівень і додати sinks.
* Sinks:
  * Console з `CompactJsonFormatter` — JSON у вкладці Console logs;
  * File `logs/<сервіс>-YYYYMMDD.json` (тека в `.gitignore`).

  Зразок справжнього запису:

```json
{"@t":"2026-11-28T21:32:07.77Z","@mt":"Request started {Method} {Path}{QueryString} from {ClientIp}","@tr":"68bab8cd7ab8a50e20f6b78afe18a5cb","@sp":"a93f2414f340e4c8",
 "Method":"GET","Path":"/api/aggregator/applications/1/full","ClientIp":"::1","SourceContext":"Recruitment.ServiceDefaults.Correlation.CorrelationIdMiddleware",
 "UserId":"anonymous","CorrelationId":"lab05-demo-card-1","ServiceName":"aggregator","Environment":"Development","MachineName":"DESKTOP-U3GORD0","ThreadId":19,
 "TraceId":"68bab8cd7ab8a50e20f6b78afe18a5cb","SpanId":"a93f2414f340e4c8"}
```

### 6.2. CorrelationId

Middleware працює так:

1. Бере заголовок `X-Correlation-Id`. Довіряє лише безпечному значенню (`^[A-Za-z0-9._-]{1,64}$`), щоб у логи не потрапило шкідливе введення (log injection).
2. Якщо заголовка немає або значення небезпечне, генерує **новий GUID**, записує його в `Request.Headers` (звідти його беруть YARP і `CorrelationIdHandler`) і логує цей факт для аудиту.
3. Кладе CorrelationId у `LogContext` і в тег span-а `correlation.id`.
4. Повертає його в заголовку відповіді. Заголовок ставиться в `OnStarting`, тож навіть після YARP, який копіює заголовки відповіді сервісу, значення одне.
5. Логує межі запиту: `Request started …` / `Request finished … with {StatusCode} in {ElapsedMs} ms`. Health checks не логуються.

`CorrelationIdHandler` додає той самий id у **кожен вихідний** HttpClient-запит, лише один раз, навіть коли resilience-handler повторює запит.

**CorrelationId ≠ TraceId.** CorrelationId створює й передає сам застосунок: це бізнес-ідентифікатор звернення, його можна назвати підтримці, а клієнт може передати власний. TraceId генерує OpenTelemetry для технічного трасування.

### 6.3. OpenTelemetry — розподілене трасування

* Інструментація:
  * ASP.NET Core — вхідні запити (без `/health`, `/alive`);
  * HttpClient — вихідні виклики;
  * **SqlClient** — і Dapper/ADO.NET (Лаб. 02), і EF Core (Лаб. 03), бо обидва працюють через Microsoft.Data.SqlClient;
  * **MongoDB.Driver** — вбудована інструментація (§3).
* Власні spans: `AddSource(ApplicationName)`, наприклад ActivitySource `Recruitment.Aggregator`. Власні метрики: `AddMeter(ApplicationName)`, наприклад meter `Recruitment.ApiGateway`.
* Sampling: `ParentBased(TraceIdRatioBased)`.
  * Development — **100 %**.
  * Production — `Telemetry:SamplingRatio`, типово 20 %.

  Рішення про вибірку приймає перший сервіс ланцюжка (Gateway), решта його успадковує, тож trace не рветься.
* Експорт: OTLP на адресу, яку передає Aspire (`OTEL_EXPORTER_OTLP_ENDPOINT`). Експорт батчевий і не блокує запити.
* Атрибути ресурсу:
  * `service.name` — від Aspire;
  * `deployment.environment.name`.

  Атрибути spans Aggregator: `application.id`, `candidate.id`, `vacancy.id`, `aggregator.partial`, `aggregator.warnings`.

**Контрольна точка:** пошук за одним CorrelationId знаходить логи всіх п'яти сервісів (§9.3). SQL- і MongoDB-spans підтверджує тест (§10).

---

## 7. Частина 5. API Gateway на YARP

[Program.cs](../src/Recruitment.ApiGateway/Program.cs) · [appsettings.json](../src/Recruitment.ApiGateway/appsettings.json) · [ProxyRoutingMiddleware.cs](../src/Recruitment.ApiGateway/ProxyRoutingMiddleware.cs) · [GatewayTrafficMiddleware.cs](../src/Recruitment.ApiGateway/GatewayTrafficMiddleware.cs) · [GatewayMetrics.cs](../src/Recruitment.ApiGateway/GatewayMetrics.cs)

### 7.1. Маршрути й кластери

| Маршрут (RouteId) | Шлях | Кластер → адреса (логічне ім'я) | Order |
|---|---|---|---|
| `aggregator` | `/api/aggregator/{**catch-all}` | `aggregator` → `https+http://aggregator` | 1 |
| `hiring-vacancies` | `/api/hiring/vacancies/{**catch-all}` → transform `PathPattern: /api/vacancies/{**catch-all}` | `hiring` → `https+http://recruitment-api` | 5 |
| `hiring-candidates`, `hiring-applications` | `/api/candidates/**`, `/api/applications/**` | `hiring` | 10 |
| `catalog-vacancies`, `catalog-companies`, `catalog-skills` | `/api/vacancies/**`, `/api/companies/**`, `/api/skills/**` | `catalog` → `https+http://vacancy-catalog-api`, `LoadBalancingPolicy: RoundRobin` | 10 |
| `talent-resumes`, `talent-interview-notes` | `/api/resumes/**`, `/api/interview-notes/**` | `talent` → `https+http://talent-profiles-api` | 10 |

* `{**catch-all}` перехоплює всі підшляхи, зокрема сам `/api/candidates` і `/api/candidates?…`.
* **Order:** менше число — вищий пріоритет. Специфічніші маршрути мають менші значення: `aggregator` — 1, маршрут із transform — 5, решта — 10. У прикладі методички `"Order": 1` фактично дає агрегатору *нижчий* пріоритет, ніж маршрутам без Order (типово 0).
* `AddServiceDiscoveryDestinationResolver()` замінює `https+http://recruitment-api` на справжню адресу з `services__recruitment-api__https__0`.
* Схема `https+http` важлива: сервіси Лаб. 02–04 мають `UseHttpsRedirection`. Через HTTP вони відповіли б 307 на свій внутрішній HTTPS-порт, і клієнт пішов би в обхід Gateway.

**Політики (5.4, додатково):**

* `HttpRequest.ActivityTimeout` — 10 с для сервісів і 15 с для aggregator (типово 100 с);
* `MaxRequestBodySize: 1048576` для маршрутів запису;
* `Metadata: { Team, Version }` для кожного маршруту, власний middleware пише їх у лог;
* `RoundRobin` для кластера каталогу.

### 7.2. CorrelationId на вході

`app.UseCorrelationId()` стоїть **до** `MapReverseProxy()`. Це той самий middleware з ServiceDefaults, у Gateway окремо нічого не реалізовано. Згенерований id записується в `Request.Headers`, а YARP копіює заголовки в проксований запит. Тест [GatewayTests](../tests/Recruitment.Platform.Tests/Gateway/GatewayTests.cs) перевіряє, що сервіс отримав той самий id, який повернувся клієнту, і що значення одне.

### 7.3. Логування й метрики Gateway

Власний конвеєр проксі:

```csharp
app.MapReverseProxy(proxy =>
{
    proxy.UseSessionAffinity();
    proxy.UseLoadBalancing();
    proxy.UsePassiveHealthChecks();
    proxy.UseMiddleware<ProxyRoutingMiddleware>();   // рішення про маршрутизацію + помилки сервісів
});
```

* **Вхідний запит** — метод, шлях, CorrelationId, час, IP клієнта (`Request started …`).
* **Рішення про маршрутизацію:** `Routing GET /api/aggregator/applications/1/full via route aggregator to cluster aggregator at https://localhost:7290/ (team platform, version v1)`.
* **Підсумок** (`GatewayTrafficMiddleware`): `{Method} {Path} -> route {Route} (cluster {Cluster}): {StatusCode} in {ElapsedMs} ms, {ResponseBytes} bytes, client {ClientIp}`.
  * Розмір рахує обгортка тіла відповіді, бо відповіді сервісів chunked і `Content-Length` не мають.
  * Рівень запису: 5xx — Error, 4xx — Warning.
* **Помилки недоступних сервісів.** `ProxyRoutingMiddleware` читає `IForwarderErrorFeature` і логує вид помилки та причину. Справжній приклад: `Upstream talent failed for GET /api/resumes: RequestTimedOut (A connection could not be established within the configured ConnectTimeout)`. Замість порожньої 502/504 клієнт отримує ProblemDetails з `correlationId` і `traceId`, без внутрішніх адрес.
* **Метрики** (meter `Recruitment.ApiGateway`, вкладка Metrics), з тегами маршруту, кластера й статусу:
  * `gateway.requests` — кількість; запити за секунду — швидкість зростання лічильника;
  * `gateway.request.duration` — гістограма; звідси середній час і перцентилі;
  * `gateway.upstream.errors` — частка помилок = errors / requests.

**Контрольна точка:** `curl -i http://localhost:5000/api/applications/1` → `200`, `x-correlation-id: a6f04bad-…`. Повний вивід — у [docs/lab05/demo-output.txt](lab05/demo-output.txt).

---

## 8. Частина 6. Aggregator

[Program.cs](../src/Recruitment.Aggregator/Program.cs) · [UpstreamClients.cs](../src/Recruitment.Aggregator/Clients/UpstreamClients.cs) · [RecruitmentAggregator.cs](../src/Recruitment.Aggregator/Aggregation/RecruitmentAggregator.cs) · [AggregatedDtos.cs](../src/Recruitment.Aggregator/Aggregation/AggregatedDtos.cs) · [AggregatorController.cs](../src/Recruitment.Aggregator/Controllers/AggregatorController.cs)

### 8.1. Typed HttpClients

```csharp
builder.Services.AddHttpClient<HiringClient>(c => c.BaseAddress = new("https+http://recruitment-api"));
builder.Services.AddHttpClient<CatalogClient>(c => c.BaseAddress = new("https+http://vacancy-catalog-api"));
builder.Services.AddHttpClient<TalentProfilesClient>(c => c.BaseAddress = new("https+http://talent-profiles-api"));
```

* Кожен клієнт — окремий клас з типізованими методами: `GetApplicationAsync`, `GetVacancyAsync`, `GetInterviewNotesAsync` тощо.
* Десеріалізація — System.Text.Json у власні контракти Aggregator ([UpstreamContracts.cs](../src/Recruitment.Aggregator/Clients/UpstreamContracts.cs)). Посилань на проєкти сервісів немає: контрактом є JSON.
* 404 від сервісу перетворюється на `null`.
* Service discovery, resilience і `X-Correlation-Id` додає ServiceDefaults.
* Resilience для Aggregator стиснуто: 1 повтор, спроба 2 с, загалом 5 с. Причина — під час перевірки з'ясувалося, що сервіс, зупинений в Aspire, не відмовляє в з'єднанні: проксі Aspire приймає його й чекає. Недоступність тому проявляється як timeout, і з типовими налаштуваннями часткова відповідь чекала б понад 8 с.

### 8.2. Паралельні запити й часткові відмови

**`GET /api/aggregator/applications/{id}/full`** — картка заявки:

1. Заявка з `recruitment-api` обов'язкова, бо без неї агрегувати нічого. Якщо її немає — **404**. Якщо сервіс недоступний — **503** ProblemDetails.
2. Далі **одночасно** (`Task.WhenAll`) виконуються три гілки:
   * кандидат з `recruitment-api`;
   * актуальна вакансія з `vacancy-catalog-api`;
   * нотатки співбесід, а за їх `resumeId` — резюме з `talent-profiles-api`.
3. Кожен виклик обгорнутий у `CallAsync`. Він логує `Calling {Service} for {Resource}` → `{Service} responded in {ElapsedMs} ms`, міряє час і перетворює будь-яку помилку на стан `unavailable` замість винятку. Помилкою вважаються: connection refused, timeout, 5xx, circuit open, некоректний JSON.
4. `CancellationToken` іде в усі виклики. Якщо клієнт сам скасував запит, `OperationCanceledException` летить далі й не перетворюється на попередження (тест `Client_cancellation_…`).
5. `Task.WaitAll` і `.Result` не використовуються.

**`GET /api/aggregator/vacancies/{id}/pipeline`** — воронка вакансії. Повний fan-out на три сервіси одночасно: вакансія, заявки на неї та підсумки співбесід. Будь-який із сервісів може бути недоступним.

**Власні spans:** `BuildApplicationCard` / `BuildVacancyPipeline`.

* Теги: `application.id`, `candidate.id`, `vacancy.id`, `aggregator.partial`, `aggregator.warnings`.
* Події: `source.unavailable` з назвою сервісу та причиною.

### 8.3. Агреговані DTO

Структура відповіді описує бізнес-сценарій рекрутера, а не копіює структури сервісів. JSON — у camelCase. `null` не серіалізується (`WhenWritingNull`): секції, яку не вдалося завантажити, у відповіді просто немає.

| Секція | Звідки |
|---|---|
| `application` — статус, оцінка, знімки назви вакансії/компанії на момент подання, історія етапів, офер | `recruitment-api` |
| `candidate` — контакти й очікування з HiringDb, резюме (headline, summary, навички, теги) з MongoDB | `recruitment-api` + `talent-profiles-api` |
| `vacancy` — **актуальна** картка: компанія, відділ, зарплатна вилка, вимоги до навичок | `vacancy-catalog-api` |
| `interviews` — раунди, середня оцінка, остання рекомендація | `talent-profiles-api` |
| `skillMatch` — вимоги вакансії проти навичок резюме: збіг %, відсутні обов'язкові | обчислюється з даних **двох** сервісів |
| `warnings`, `sources` — що не вдалося й чому; стан і тривалість кожного виклику | Aggregator |

**Перевірка узгодженості.** Нотатки інших заявок, резюме іншого кандидата, кандидат чи вакансія з «чужим» Id відкидаються з попередженням. Перейменування вакансії після подання заявки показується як попередження. Повна відповідь — [docs/lab05/card-1.json](lab05/card-1.json), скорочено:

```json
{"application":{"id":1,"status":"Hired","score":9,"vacancyTitleAtApply":"Senior .NET Developer", "history":[…], "offer":{"salary":5200.00,"currency":"USD","status":"Accepted"}},
 "candidate":{"id":1,"fullName":"Олена Кравець","resumeId":"650000000000000000001001","skills":[{"name":"C#","years":7,"level":"Expert"}, …]},
 "vacancy":{"id":1,"title":"Senior .NET Developer","company":"Softonix","salary":{"min":4500.00,"max":6000.00,"currency":"USD"},"requiredSkills":[…]},
 "interviews":{"rounds":2,"averageScore":8.8,"latestRecommendation":"Hire","notes":[…]},
 "skillMatch":{"requiredCount":7,"matchedCount":5,"matchPercent":71,"missingMandatory":["English B2+"],"missingOptional":["Менторство"]},
 "warnings":[],
 "sources":[{"service":"recruitment-api","resource":"application 1","status":"ok","elapsedMs":149}, … ]}
```

**Контрольна точка** (справжній вивід — [docs/lab05/partial-output.txt](lab05/partial-output.txt)): `talent-profiles-api` зупинено → `GET /api/aggregator/applications/1/full` повертає **200 за 4,3 с**, а не 500:

```json
"warnings":["talent-profiles-api is unavailable: interview notes of application 1 was not loaded (timeout)."],
"sources":[{"service":"recruitment-api","resource":"application 1","status":"ok","elapsedMs":4},
           {"service":"recruitment-api","resource":"candidate 1","status":"ok","elapsedMs":3},
           {"service":"vacancy-catalog-api","resource":"vacancy 1","status":"ok","elapsedMs":7},
           {"service":"talent-profiles-api","resource":"interview notes of application 1","status":"unavailable","elapsedMs":4240,"error":"timeout"},
           {"service":"talent-profiles-api","resource":"resume","status":"skipped","elapsedMs":0,"error":"talent-profiles-api is unavailable"}]
```

Секцій `interviews` і `skillMatch` у відповіді немає, а `application`, `candidate` і `vacancy` присутні.

---

## 9. Частина 7. Тестування та моніторинг

### 9.1. Запуск усієї системи

`dotnet run --project src/Recruitment.AppHost` → Dashboard відкривається з консолі.

* Усі ресурси мають стан *Running*, проєкти — *Healthy*: їх `/health` опитує сам Aspire (`WithHttpHealthCheck`).
* Під час старту в логах немає записів рівня Error. Є два очікувані попередження, обидва — з попередніх робіт:
  * «You do not have a valid license key» від AutoMapper/MediatR: ключ необов'язковий ([docs/lab04-talent-profiles.md §1.4](lab04-talent-profiles.md#14-ліцензійний-ключ-mediatr--automapper-необовязково));
  * «Sensitive data logging is enabled» від EF Core у `vacancy-catalog-api`: у Development це увімкнено свідомо, щоб бачити параметри SQL (Лаб. 03).

### 9.2. End-to-end через Gateway ([scripts/demo-lab05.sh](../scripts/demo-lab05.sh) → [docs/lab05/demo-output.txt](lab05/demo-output.txt))

```
== GET / -> 200                                     (маршрути шлюзу)
== GET /api/candidates/1 -> 200                     recruitment-api
== GET /api/applications?vacancyId=1 -> 200         recruitment-api
== GET /api/hiring/vacancies/1 -> 200               recruitment-api (transform шляху)
== GET /api/vacancies?page=1&pageSize=2 -> 200      vacancy-catalog-api
== GET /api/companies/1 -> 200                      vacancy-catalog-api
== GET /api/resumes?limit=1 -> 200                  talent-profiles-api
== GET /api/interview-notes?applicationId=1 -> 200  talent-profiles-api
== POST /api/candidates -> 201                      запис через Gateway
== PUT /api/candidates/10002 -> 200
== DELETE /api/candidates/10002 -> 204
== GET /api/candidates/10002 -> 404
== GET /api/aggregator/applications/1/full -> 200   0.036s
== GET /api/aggregator/vacancies/1/pipeline -> 200
== GET /api/aggregator/applications/9999/full -> 404   ProblemDetails з correlationId і traceId
== GET https://localhost:7067/api/candidates/1 -> 200  напряму, в обхід Gateway
```

У кожній відповіді через Gateway є `X-Correlation-Id`. Якщо клієнт передав свій (`lab05-demo-card-…`), повертається саме він.

### 9.3. Один запит через усі сервіси

Нижче — усі записи логів картки заявки з одним CorrelationId, з File sinks п'яти сервісів ([повний витяг](lab05/correlation-logs.txt)). У всіх записів **той самий TraceId** `b36ac471…`, тобто це один trace: Gateway → Aggregator → три сервіси → бази.

```
21:34:53.460 | gateway             | Request started … / Routing … via route aggregator to cluster aggregator …
21:34:53.462 | aggregator          | Request started …
21:34:53.464 | aggregator          | Calling recruitment-api for application 1
21:34:53.471 | aggregator          | recruitment-api responded in 6 ms
21:34:53.471 | aggregator          | Calling recruitment-api for candidate 1          ┐
21:34:53.472 | aggregator          | Calling vacancy-catalog-api for vacancy 1        ├ три виклики стартують одночасно
21:34:53.472 | aggregator          | Calling talent-profiles-api for interview notes  ┘
21:34:53.473 | vacancy-catalog-api | Request started …  → Executed DbCommand (EF Core SQL)
21:34:53.473 | talent-profiles-api | Request started …  → MongoDB-команди aggregate / find
21:34:53.483 | aggregator          | Calling talent-profiles-api for resume 650000000000000000001001
21:34:53.492 | aggregator          | Application card 1 built: 5/5 sources ok, 0 warnings
21:34:53.493 | gateway             | GET /api/aggregator/applications/1/full -> route aggregator (cluster aggregator): 200 in 33.2 ms, 3603 bytes
```

### 9.4. Як знайти це в Dashboard

* **Structured logs.** Фільтр `CorrelationId` = значення з заголовка відповіді показує записи `gateway`, `aggregator`, `recruitment-api`, `vacancy-catalog-api`, `talent-profiles-api`. У деталях запису видно властивості ServiceName, Environment, MachineName, ThreadId, TraceId, SpanId і посилання на trace.
* **Traces.** Знайдіть trace `gateway: GET /api/aggregator/applications/{id}/full`. Ієрархія:
  * `gateway` → `aggregator`;
  * у `aggregator` — span `BuildApplicationCard`, під ним HTTP-виклики;
  * у кожному сервісі — його вхідний span і spans бази даних: SQL `HiringDb` / `VacancyCatalogDb` і MongoDB `aggregate`/`find`.

  Виклики `candidate`, `vacancy` і `interview notes` на часовій шкалі **перекриваються**, тобто йдуть паралельно. Під час відмови в trace видно error-spans HTTP-клієнта й подію `source.unavailable`.
* **Metrics.** `gateway.requests`, `gateway.request.duration`, `gateway.upstream.errors`, а також стандартні `http.server.request.duration` і `http.client.request.duration`.

### 9.5. Сценарії відмов

| Сценарій | Результат |
|---|---|
| Stop `talent-profiles-api` → картка заявки | 200: `application`, `candidate`, `vacancy` є; у `warnings` — недоступність talent-profiles-api, у `sources` — `unavailable` / `skipped` ([вивід](lab05/partial-output.txt)) |
| Помилка залогована | `aggregator`: Warning `talent-profiles-api is unavailable: interview notes of application 1 failed after 4240 ms (timeout)` з винятком `TimeoutRejectedException`, плюс події Polly про кожну спробу ([витяг](lab05/failure-logs.txt)) |
| Той самий сервіс напряму через Gateway (`/api/resumes`) | 504 ProblemDetails `Upstream service is unavailable` з `correlationId`; Gateway логує Error `RequestTimedOut (A connection could not be established within the configured ConnectTimeout)` |
| Stop `recruitment-api` → картка заявки | 503 ProblemDetails: без заявки картку не побудувати (тест `Missing_application_returns_null_and_unavailable_hiring_throws`) |
| Start сервісу знову | відповідь знову повна: `warnings: []`, усі `sources` у стані `ok` |

### 9.6. Gateway проти прямого виклику

Прямий виклик `https://localhost:7067/api/candidates/1` повертає ті самі дані. Але `X-Correlation-Id` тоді генерує вже сам сервіс, і в логах немає записів `gateway` про маршрут, тривалість, розмір і IP клієнта. Тобто Gateway не просто проксує: він додає наскрізну кореляцію, логування трафіку, метрики й ProblemDetails для недоступних сервісів.

---

## 10. Автоматичні тести

[tests/Recruitment.Platform.Tests](../tests/Recruitment.Platform.Tests) містить 22 тести. Тести Лаб. 02–04 (188) проходять без змін.

| Набір | Що перевіряє |
|---|---|
| [CorrelationIdTests](../tests/Recruitment.Platform.Tests/ServiceDefaults/CorrelationIdTests.cs) | новий GUID, коли заголовка немає (видно і в `Request.Headers`, і у відповіді); безпечне значення клієнта зберігається; небезпечне (`<script>`, задовге) замінюється; handler додає id у вихідний запит лише раз, навіть під час повтору |
| [DatabaseTracingTests](../tests/Recruitment.Platform.Tests/ServiceDefaults/DatabaseTracingTests.cs) | справжні SQL Server і MongoDB (Testcontainers) + `AddServiceDefaults()` + in-memory exporter: `SELECT` і `insert` стають spans (SqlClient і `MongoDB.Driver`) |
| [RecruitmentAggregatorTests](../tests/Recruitment.Platform.Tests/Aggregator/RecruitmentAggregatorTests.cs) | повна картка з трьох сервісів і збіг навичок; **часткова картка** при недоступному talent-profiles-api; **паралельність** — «бар'єр»: каталог і talent відповідають лише тоді, коли інший уже отримав запит, тож послідовні виклики не пройшли б; 404 і 503; відкидання чужих даних; скасування клієнтом; воронка при недоступному каталозі |
| [GatewayTests](../tests/Recruitment.Platform.Tests/Gateway/GatewayTests.cs) | справжній Gateway (його `appsettings.json`) з підставним forwarder-ом: 7 маршрутів резолвлять логічні імена в потрібні хости, зокрема transform шляху; той самий `X-Correlation-Id` у сервісу й у клієнта (одне значення); недоступний сервіс → 502 ProblemDetails з correlationId; невідомий шлях → 404 без звернення до сервісів |

```
Passed!  - Failed: 0, Passed: 35, Total: 35 - Recruitment.Tests.dll
Passed!  - Failed: 0, Passed: 22, Total: 22 - Recruitment.Platform.Tests.dll
Passed!  - Failed: 0, Passed: 93, Total: 93 - TalentProfiles.Tests.dll
Passed!  - Failed: 0, Passed: 60, Total: 60 - VacancyCatalog.Tests.dll
```

---

## 11. Що здається

| Вимога | Де |
|---|---|
| Git-репозиторій з AppHost, ServiceDefaults, Gateway, Aggregator і трьома сервісами; README з інструкцією запуску | https://github.com/NatalieShostak6/Recruitment2, гілка `lab-05`; §1 |
| Усі ресурси запущені й працюють | [docs/lab05/demo-output.txt](lab05/demo-output.txt): кожен сервіс і Aggregator відповідають через Gateway (§9.1–9.2) |
| Trace агрегувального запиту | [docs/lab05/correlation-logs.txt](lab05/correlation-logs.txt): один TraceId у записах Gateway, Aggregator і трьох сервісів, з паралельними викликами (§9.3); spans SQL Server і MongoDB підтверджує тест `DatabaseTracingTests` (§10) |
| Логи, відфільтровані за одним CorrelationId | [docs/lab05/correlation-logs.txt](lab05/correlation-logs.txt): усі записи п'яти сервісів з одним CorrelationId (§9.3) |
| Демонстрація: часткова відповідь Aggregator при зупиненому сервісі | Stop `talent-profiles-api` → `bash scripts/demo-lab05.sh partial` ([приклад виводу](lab05/partial-output.txt), [логи](lab05/failure-logs.txt)) |

---

## 12. Робота з Git

* `main` — стабільна гілка. Лаб. 02, 03 і 04 уже злиті в неї (PR #1–#3).
* `lab-05` відгалужена від **актуального `main`** (після злиття Лаб. 04). Тому діапазон `main..lab-05` містить лише коміти Лаб. 05, і система перевірки бере саме його. Pull Request `lab-05 → main` відкривається **після** здачі.
* Кожна частина роботи — окрема feature-гілка, злита в `lab-05` через `merge --no-ff`:
  1. `feature/lab05-service-defaults` (Ч. 3–4);
  2. `feature/lab05-gateway` (Ч. 5);
  3. `feature/lab05-aggregator` (Ч. 6);
  4. `feature/lab05-apphost` (Ч. 1–2, налаштування таймаутів за результатами запуску);
  5. `feature/lab05-tests` (Ч. 7, автотести);
  6. `feature/lab05-docs`.

---

## 13. Відповідність критеріям приймання

| Критерій | Де виконано |
|---|---|
| Структура Aspire solution: AppHost, ServiceDefaults, Gateway, Aggregator, три мікросервіси | §3, [Recruitment.sln](../Recruitment.sln) |
| AppHost запускає всі компоненти, включно з контейнерами SQL Server і MongoDB | [AppHost.cs](../src/Recruitment.AppHost/AppHost.cs), §4 |
| ServiceDefaults — однакове структуроване логування Serilog для всіх сервісів | [Extensions.cs](../src/Recruitment.ServiceDefaults/Extensions.cs) `AddSerilogLogging`, §6.1 |
| OpenTelemetry: вхідні запити, вихідні HTTP-виклики, операції з БД (SQL і MongoDB) | `ConfigureOpenTelemetry`, §6.3; тест `DatabaseTracingTests` |
| Gateway маршрутизує через YARP із service discovery | [appsettings.json](../src/Recruitment.ApiGateway/appsettings.json), `AddServiceDiscoveryDestinationResolver`, §7.1; `GatewayTests` |
| CorrelationId генерується в Gateway і передається через усі сервіси | §6.2, §7.2, §9.3 |
| Наявні мікросервіси інтегровані з мінімальними змінами | §5: лише `Program.cs` і конфігурація логування |
| Aggregator: паралельні запити через Task.WhenAll і часткові відмови | [RecruitmentAggregator.cs](../src/Recruitment.Aggregator/Aggregation/RecruitmentAggregator.cs), §8.2, §9.5 |
| Dashboard показує логи, трасування й метрики всіх компонентів | §9.4 |
| Повний шлях Gateway → Aggregator → мікросервіси → БД в одному trace | §9.3 (один TraceId у п'яти сервісах), §9.4 |
| Структуровані логи: ServiceName, CorrelationId, Environment, MachineName, TraceId, SpanId | §6.1 (справжній запис) |
| Gateway логує рішення про маршрутизацію, тривалість і помилки | [ProxyRoutingMiddleware.cs](../src/Recruitment.ApiGateway/ProxyRoutingMiddleware.cs), [GatewayTrafficMiddleware.cs](../src/Recruitment.ApiGateway/GatewayTrafficMiddleware.cs), §7.3 |
| Typed HttpClients в Aggregator працюють через service discovery і передають CorrelationId | [UpstreamClients.cs](../src/Recruitment.Aggregator/Clients/UpstreamClients.cs), §8.1; §9.3 |

---

## 14. Відповіді на контрольні питання

**1. Роль AppHost і ServiceDefaults. Чому AppHost без бізнес-логіки?**

* AppHost описує, *що* запустити й як ресурси пов'язані між собою: контейнери, бази, проєкти, посилання, порядок. Він керує життєвим циклом цих ресурсів під час розробки і генерує їм конфігурацію: рядки підключення, адреси сервісів, OTLP-endpoint.
* ServiceDefaults — бібліотека, яку підключає кожен сервіс. Вона дає однакові наскрізні можливості: логування, трасування, health checks, service discovery, resilience, CorrelationId.
* AppHost — інструмент розробки й опис топології, у production його немає. Бізнес-логіка в ньому не виконалася б у розгорнутій системі й зв'язала б оркестрацію з доменом.

**2. Як працює service discovery? Чому `recruitment-api` можна використовувати як адресу?**

* `WithReference(hiring)` передає сервісу-клієнту конфігурацію `services__recruitment-api__https__0=https://localhost:7067` (і `__http__0`).
* `AddServiceDiscovery()` у HttpClient або resolver YARP підставляє її замість хоста `recruitment-api` в URI.
* Схема `https+http://` означає «HTTPS, якщо є, інакше HTTP».
* В іншому середовищі (Kubernetes) те саме ім'я резолвиться через DNS або іншого провайдера, і код не змінюється.

**3. Різниця між `WithReference()` і `WaitFor()`. Чому потрібні обидва?**

* `WithReference` — це *конфігурація*: рядок підключення чи адреса потрібного ресурсу.
* `WaitFor` — це *порядок запуску*: ресурс не стартує, доки залежність не стане Running/Healthy.
* Без `WaitFor` сервіс отримав би рядок підключення до бази, яка ще не приймає з'єднань, і впав би на міграції чи сідінгу. Без `WithReference` він би дочекався бази, але не знав би, як до неї підключитися.

**4. Чим CorrelationId відрізняється від TraceId? Навіщо обидва?**

* TraceId генерує OpenTelemetry. Він технічний, змінюється з кожним новим trace, і його може не бути, якщо trace не потрапив у вибірку.
* CorrelationId — ідентифікатор звернення на рівні застосунку:
  * клієнт може передати власний (номер тікета підтримки);
  * він повертається клієнту, логується завжди, незалежно від sampling;
  * його можна зберегти в бізнес-даних;
  * він може об'єднати кілька trace одного звернення (повтори, асинхронні кроки).
* TraceId потрібен для аналізу продуктивності й структури викликів, CorrelationId — для пошуку конкретного звернення.

**5. Як CorrelationId передається від Gateway до сервісів і далі?**

1. Middleware Gateway пише його в `Request.Headers`.
2. YARP копіює заголовки вхідного запиту в проксований.
3. Middleware сервісу (Aggregator) бере його з заголовка.
4. `CorrelationIdHandler` додає той самий заголовок у кожен вихідний запит typed-клієнтів.
5. Middleware мікросервісів знову бере його з заголовка.

На кожному кроці id потрапляє в `LogContext`.

**6. Чому логи Serilog лише в консолі не з'являються у Structured logs?**

Вкладка Structured logs отримує записи по OTLP від провайдера логування OpenTelemetry. Консоль Dashboard просто показує stdout процесу як текст. Serilog за замовчуванням замінює логування повністю, тому без `writeToProviders: true` провайдер OpenTelemetry не отримує жодного запису.

**7. Що таке span і trace? Як в одному trace опиняються spans різних сервісів?**

* Span — одиниця роботи з початком, тривалістю, атрибутами й статусом: вхідний HTTP-запит, виклик HttpClient, SQL-команда.
* Trace — дерево spans з одним TraceId.
* HttpClient-інструментація і YARP передають заголовок W3C `traceparent` (TraceId + id батьківського span-а). ASP.NET Core-інструментація сервісу продовжує trace з цього контексту, тож spans різних процесів мають спільний TraceId і правильних батьків.

**8. Чому `Task.WhenAll`, а не послідовні виклики? Чому заборонені `Task.WaitAll` і `.Result`?**

* Незалежні виклики паралельно займають стільки часу, скільки найповільніший з них, а не їх суму.
* `WaitAll` і `.Result` блокують потік пулу на весь час очікування мережі. Під навантаженням це виснажує пул потоків і знижує масштабованість, а з контекстом синхронізації може спричинити deadlock.
* `await Task.WhenAll` звільняє потік, поки триває I/O.

**9. Як Aggregator має поводитися, якщо один із сервісів недоступний?**

* Повертати те, що вдалося зібрати (200), і пояснювати, чого бракує: `warnings` і `sources` зі станом і причиною. Помилку треба детально залогувати.
* Відмовляти (503) лише тоді, коли недоступні дані, без яких відповідь втрачає сенс, — тут це сама заявка.
* Короткі таймаути потрібні, щоб «часткова» відповідь не стала «повільною».

**10. Навіщо Gateway, якщо клієнт міг би звертатися до сервісів напряму?**

* Одна адреса замість п'яти; внутрішня топологія схована, сервіси можна переміщати, масштабувати й перейменовувати.
* Наскрізні задачі в одному місці: CorrelationId, логування трафіку, метрики, таймаути, ліміти розміру тіла, а надалі автентифікація й rate limiting.
* Єдиний формат помилок для недоступних сервісів.

**11. Що станеться з агрегувальним запитом, якщо Aggregator без обробки часткових відмов, а один сервіс недоступний?**

`await Task.WhenAll` кине виняток першої невдалої задачі. Клієнт отримає 500, хоча дані інших двох сервісів були вже отримані. Крім того, запит чекатиме повний таймаут недоступного сервісу. Тобто відмова одного сервісу каскадно «валить» усю функцію, а Aggregator стає єдиною точкою відмови для всіх сервісів, які він опитує.
