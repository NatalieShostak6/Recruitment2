# Recruitment — Vacancy Catalog API (Практичне заняття №3)

**Тема:** ASP.NET. Тришарова архітектура на базі Entity Framework Core.
**Що це:** мікросервіс контексту **Vacancy Catalog** на реляційній базі **Проєкту №2** з Лаб. 01 (`VacancyCatalogDb`): компанії, профілі компаній, відділи, навички, вакансії та зв'язок «вакансія ↔ навичка». Схема бази тепер **генерується з C#-моделей міграціями EF Core (Code-First)**, а доступ до даних — Repository / Unit of Work на EF Core замість ручного ADO.NET/Dapper з Лаб. 02.

> Попередні роботи: Лаб. 01 (проєктування трьох баз) — [docs/lab01-databases.md](docs/lab01-databases.md); Лаб. 02 (Hiring API на ADO.NET + Dapper) — [docs/lab02-hiring-api.md](docs/lab02-hiring-api.md). Обидва мікросервіси живуть в одному рішенні й запускаються однією командою.

---

## Зміст

1. [Швидкий старт](#1-швидкий-старт)
2. [Міграції EF Core](#2-міграції-ef-core)
3. [Схема рішення](#3-схема-рішення)
4. [Частина 1. Модель, Fluent API, зв'язки](#4-частина-1-модель-fluent-api-звязки)
5. [Частина 2. Repository / Unit of Work, три способи завантаження](#5-частина-2-repository--unit-of-work-три-способи-завантаження)
6. [Частина 3. BLL, DTO, AutoMapper, Web API](#6-частина-3-bll-dto-automapper-web-api)
7. [Частина 4. Сідінг, пагінація, валідація, помилки, Serilog, специфікації](#7-частина-4-сідінг-пагінація-валідація-помилки-serilog-специфікації)
8. [Тести](#8-тести)
9. [Що здається / знімки екрана](#9-що-здається--знімки-екрана)
10. [Робота з Git](#10-робота-з-git)
11. [Відповідність критеріям приймання](#11-відповідність-критеріям-приймання)
12. [Відповіді на контрольні питання](#12-відповіді-на-контрольні-питання)

---

## 1. Швидкий старт

### 1.1. Вимоги

| Що | Версія | Перевірка |
|---|---|---|
| .NET SDK | 10.0 (LTS) | `dotnet --list-sdks` |
| Docker Desktop | запущений | `docker info` |
| dotnet-ef | 10.0.15, локальний інструмент репозиторію | `dotnet tool restore` |
| Довірений dev-сертифікат HTTPS | — | `dotnet dev-certs https --trust` (один раз) |

### 1.2. Запуск однією командою (Aspire)

```bash
git clone https://github.com/NatalieShostak6/Recruitment2.git
cd Recruitment2
git checkout lab-03
dotnet run --project src/Recruitment.AppHost
```

Aspire піднімає контейнер SQL Server, створює бази `HiringDb` і `VacancyCatalogDb` і запускає обидва API. **`vacancy-catalog-api`** стартує з `Database__ApplyMigrations=true` і `Database__Seed=true`: перед прийомом запитів він застосовує міграції (`MigrateAsync`) і виконує ідемпотентний сідінг. У консолі з'являється посилання на Aspire Dashboard; у рядку `vacancy-catalog-api` є посилання **Swagger UI** (`https://localhost:7171/swagger`).

### 1.3. Запуск без Aspire (SQL Server з `docker-compose.yml` Лаб. 01)

```bash
docker compose up -d mssql                     # SQL Server на localhost,1433
dotnet run --project src/VacancyCatalog.Api --launch-profile https
```

У Development ([appsettings.Development.json](src/VacancyCatalog.Api/appsettings.Development.json)) API підключається до `localhost,1433` і **сам** застосовує міграції та сідінг до бази **`VacancyCatalogEf`**. Окреме ім'я бази обрано навмисно: у цьому ж контейнері вже є `VacancyCatalogDb`, створена скриптом Лаб. 01, і Code-First її не чіпає.

Рядок підключення перевизначається змінною оточення (саме так його передає Aspire):

```bash
export ConnectionStrings__VacancyCatalogDb="Server=...;Database=...;User Id=...;Password=...;TrustServerCertificate=True"
```

### 1.4. Ліцензійний ключ AutoMapper (необов'язково)

AutoMapper 15+ потребує безкоштовного Community-ключа ([automapper.io](https://automapper.io)). Без ключа все працює, але в лог пишеться попередження. Ключ не комітиться:

```bash
dotnet user-secrets init --project src/VacancyCatalog.Api
dotnet user-secrets set "AutoMapper:LicenseKey" "<ключ>" --project src/VacancyCatalog.Api
```

---

## 2. Міграції EF Core

`CatalogDbContext` і міграції лежать у **VacancyCatalog.Dal**, рядок підключення — у **VacancyCatalog.Api** (стартовий проєкт, там же пакет `Microsoft.EntityFrameworkCore.Design`). Тому в командах вказуються обидва проєкти. `dotnet-ef` закріплено в маніфесті [dotnet-tools.json](dotnet-tools.json), тож версія інструмента збігається з версією EF Core:

```bash
dotnet tool restore                                    # один раз: встановлює dotnet-ef 10.0.15 з маніфесту

# створити міграцію (так створено InitialCreate)
dotnet ef migrations add InitialCreate \
    --project src/VacancyCatalog.Dal --startup-project src/VacancyCatalog.Api

# застосувати до бази з appsettings.Development.json (localhost,1433 → VacancyCatalogEf)
dotnet ef database update \
    --project src/VacancyCatalog.Dal --startup-project src/VacancyCatalog.Api -- --environment Development

# SQL-скрипт для перегляду/ручного застосування (ідемпотентний — безпечно запускати повторно)
dotnet ef migrations script --idempotent \
    --project src/VacancyCatalog.Dal --startup-project src/VacancyCatalog.Api \
    -o src/VacancyCatalog.Dal/Migrations/Scripts/InitialCreate.sql
```

> У методичці середовище передається як `--environment Development`. У `dotnet-ef` 10 такого параметра немає, тому аргументи для застосунку передаються після `--`. Без нього `dotnet ef` і так використовує `Development`.

| Артефакт | Файл |
|---|---|
| Початкова міграція | [Migrations/20261128142958_InitialCreate.cs](src/VacancyCatalog.Dal/Migrations/20261128142958_InitialCreate.cs) |
| Знімок моделі | [Migrations/CatalogDbContextModelSnapshot.cs](src/VacancyCatalog.Dal/Migrations/CatalogDbContextModelSnapshot.cs) |
| Згенерований SQL-скрипт | [Migrations/Scripts/InitialCreate.sql](src/VacancyCatalog.Dal/Migrations/Scripts/InitialCreate.sql) |

**Production / CI.** У [appsettings.json](src/VacancyCatalog.Api/appsettings.json) `ApplyMigrations` і `Seed` вимкнено, а застосунок працює під логіном `catalog_app` з мінімальними правами (лише читання/запис даних, Лаб. 01). Схему там оновлює ідемпотентний SQL-скрипт під обліковим записом з правами DDL. Сідінг у середовищі `Production` не виконується навіть з `Seed=true`.

**Контрольна точка (перевірено на SQL Server):** у базі є всі шість таблиць і `__EFMigrationsHistory`, складений ключ `PK_VacancySkills (VacancyId, SkillId)`, CHECK-обмеження зарплат (`CK_Vacancies_SalaryPositive`, `CK_Vacancies_SalaryRange`), унікальні індекси `UX_Vacancies_Slug` / `UX_Companies_Slug` (фільтровані `[IsDeleted] = 0`) і `UX_Skills_Name`. Те саме перевіряє тест `Migration_creates_schema_with_constraints_and_reference_data`.

---

## 3. Схема рішення

```mermaid
flowchart LR
    C["Клієнт<br/>Swagger / curl"] -->|HTTP + JSON| API
    subgraph API["VacancyCatalog.Api"]
        CT["Controllers<br/>+ явні валідатори"]
        EH["ExceptionToProblemDetailsHandler"]
        SL["Serilog + CorrelationId"]
    end
    subgraph BLL["VacancyCatalog.Bll"]
        S["Services"]
        SP["Specifications"]
        V["FluentValidation"]
        M["DTO + AutoMapper"]
    end
    subgraph DAL["VacancyCatalog.Dal"]
        U["UnitOfWork"]
        R["GenericRepository&lt;T&gt;<br/>Vacancy (eager) · Company (explicit)<br/>VacancySkill (LINQ M:N)"]
        CTX["CatalogDbContext<br/>Fluent API · Migrations · Seeding"]
    end
    DOM["VacancyCatalog.Domain<br/>сутності з бізнес-правилами"]
    DB[("SQL Server<br/>VacancyCatalogDb")]

    CT -->|DTO| S
    S -->|специфікації| U
    U --> R --> CTX -->|LINQ to Entities → SQL| DB
    BLL -.-> DOM
    DAL -.-> DOM
```

Структура та сама, що в Лаб. 02: **Api → Bll → Dal**, сутності й винятки — у **Domain**. Архітектурні тести перевіряють, що збірка API не посилається на DAL та EF Core, BLL не посилається на EF Core (працює лише через репозиторії й Unit of Work), а Domain не має залежностей.

| Проєкт | Призначення |
|---|---|
| [VacancyCatalog.Domain](src/VacancyCatalog.Domain) | сутності (приватні setter-и, правила в методах), enum-и, доменні винятки, read-model для M:N |
| [VacancyCatalog.Dal](src/VacancyCatalog.Dal) | `CatalogDbContext`, конфігурації Fluent API, міграції, репозиторії, `UnitOfWork`, сідінг та ініціалізація БД |
| [VacancyCatalog.Bll](src/VacancyCatalog.Bll) | сервіси, DTO, профілі AutoMapper, валідатори FluentValidation, специфікації, `PagedResult<T>` |
| [VacancyCatalog.Api](src/VacancyCatalog.Api) | контролери, глобальний обробник винятків, Serilog, middleware кореляції, Swagger |
| [VacancyCatalog.Tests](tests/VacancyCatalog.Tests) | unit-, API- та інтеграційні тести (SQL Server у Testcontainers) |
| [Recruitment.AppHost](src/Recruitment.AppHost) | Aspire: SQL Server + обидві бази + обидва API |

Відповідність домену методички «Каталог»:

| Методичка | Цей проєкт |
|---|---|
| `Product` (ціна в конструкторі, `RemoveStock`/`AddStock`) | `Vacancy` (зарплатна вилка — `ChangeSalary`, життєвий цикл — `Publish`/`Close`, навички — `AddSkill`/`RemoveSkill`) |
| `ProductDetail` (1:1, PK = FK) | `CompanyProfile` (1:1 з `Company`, PK `CompanyId` = FK) |
| `ProductImage` (1:N) | `Department` (1:N з `Company`); також `Company → Vacancies` |
| `Category` | `Skill` (довідник навичок) |
| `ProductCategory` з `AddedAt` (M:N) | `VacancySkill` з `RequiredLevel`, `IsMandatory`, `AddedAt` |
| `Sku` — унікальний, дубль → 409 | `Slug` вакансії/компанії, `Name` навички — унікальні, дубль → 409 |

---

## 4. Частина 1. Модель, Fluent API, зв'язки

### 4.1. Сутності — бізнес-правила в методах

Усі властивості мають `private set`. EF Core матеріалізує сутності через приватний конструктор, а колекції заповнює через поля `_skills`, `_vacancies`, `_departments`. Назовні колекції видно як `IReadOnlyCollection<T>`. Приклад: [Vacancy.cs](src/VacancyCatalog.Domain/Entities/Vacancy.cs).

| Правило | Де перевіряється | Порушення |
|---|---|---|
| slug — лише `a-z`, `0-9`, `-` | конструктор `Vacancy`/`Company` | `DomainException` → 409 |
| зарплата > 0, `SalaryMin ≤ SalaryMax` | `Vacancy.ChangeSalary` | `DomainException` → 409 |
| нова вакансія — чернетка; публікація лише з ≥ 1 навичкою; не можна опублікувати відкриту чи закрити закриту | `Publish` / `Close` | `DomainException` → 409 |
| навичка у вакансії — без дублів, ≤ 30; у відкритій вакансії лишається ≥ 1 | `AddSkill` / `RemoveSkill` | `DomainException` → 409 |
| компанію з відкритими вакансіями не можна видалити; разом з нею м'яко видаляються відділи й вакансії | `Company.MarkDeleted` | `DomainException` → 409 |
| рік заснування 1800–2100, кількість працівників > 0 | `CompanyProfile.Update` | `DomainException` → 409 |

Ті самі обмеження продубльовано в БД як CHECK (захист від запису в обхід домену). Тест `Check_constraint_rejects_invalid_salary_written_around_the_domain` вставляє рядок «сирим» SQL і отримує помилку 547 від `CK_Vacancies_SalaryRange`.

### 4.2. Fluent API

Кожна сутність має власний `IEntityTypeConfiguration<T>` у [Configurations](src/VacancyCatalog.Dal/Configurations), а підключаються вони централізовано одним рядком:

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder) =>
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogDbContext).Assembly);
```

| Що налаштовано | Приклад |
|---|---|
| назви таблиць, ключі, `HasMaxLength`, nullable | `builder.Property(v => v.Title).IsRequired().HasMaxLength(200)` |
| типи колонок | `decimal(18,2)` для зарплат, `char(3)` для валюти, `datetime2(3)`, `rowversion` |
| enum як рядок + CHECK зі списком значень, згенерованим з enum | `HasConversion<string>()`, `CK_Vacancies_WorkMode: [WorkMode] IN (N'Onsite', N'Hybrid', N'Remote')` |
| значення за замовчуванням у БД | `HasDefaultValueSql("SYSUTCDATETIME()")`, `HasDefaultValue(SkillLevel.Intermediate)` |
| CHECK-обмеження | `CK_Vacancies_SalaryPositive`, `CK_Vacancies_SalaryRange`, `CK_Companies_Slug`, `CK_CompanyProfiles_*` |
| індекси під конкретні запити (як у schema.sql Лаб. 01) | фільтровані унікальні `UX_*_Slug`; `IX_Vacancies_Feed` (`PublishedAt DESC`, `INCLUDE`, фільтр `IsOpen = 1 AND IsDeleted = 0`); `IX_VacancySkills_Skill_Level` |
| оптимістична конкурентність | `RowVersion` → `IsRowVersion()`; конфлікт → 409 |
| м'яке видалення | `IsDeleted` + глобальний фільтр `HasQueryFilter(e => !e.IsDeleted)`; `Remove()` перетворюється на `UPDATE` у `SaveChanges` |

### 4.3. Зв'язки

| Зв'язок | Налаштування | ON DELETE |
|---|---|---|
| **1:1** `Company ↔ CompanyProfile` | `HasOne(c => c.Profile).WithOne(p => p.Company).HasForeignKey<CompanyProfile>(p => p.CompanyId)` — PK профілю є FK | CASCADE |
| **1:N** `Company → Departments` | `HasMany(c => c.Departments).WithOne(d => d.Company)` | CASCADE |
| **1:N** `Company → Vacancies`, `Department → Vacancies` | `HasMany(...).WithOne(...)` / `HasOne(v => v.Department).WithMany()` | NO ACTION (не зносити вакансії тихо; уникнути «multiple cascade paths») |
| **M:N** `Vacancy ↔ Skill` через `VacancySkill` | складений ключ `HasKey(vs => new { vs.VacancyId, vs.SkillId })`, два `HasOne(...).WithMany(...)` | CASCADE від вакансії, NO ACTION від навички |

M:N описано **явною проміжною сутністю**: у зв'язку є власні поля `RequiredLevel`, `IsMandatory` і `AddedAt` (DEFAULT `SYSUTCDATETIME()`). Автоматичне M:N в EF Core (skip-навігації) такі поля зберегти не дозволило б.

---

## 5. Частина 2. Repository / Unit of Work, три способи завантаження

### 5.1. Async Generic Repository

[IGenericRepository&lt;T&gt;](src/VacancyCatalog.Dal/Repositories/Interfaces.cs) має той самий контракт, що в Лаб. 02: `GetByIdAsync`, `GetAllAsync`, `AddAsync`, `Update`, `Delete`, `SaveChangesAsync`. Тепер його реалізує [GenericRepository&lt;T&gt;](src/VacancyCatalog.Dal/Repositories/GenericRepository.cs) через `DbSet<T>`. Методи, що звертаються до БД, асинхронні й приймають `CancellationToken`. `Update`/`Delete` лише змінюють стан сутності в контексті, тому синхронні. Для Specification pattern додано `ListAsync(spec)`, `ListAsync<TResult>(spec)` (з проєкцією), `CountAsync(spec)` і `FirstOrDefaultAsync(spec)`.

### 5.2. Три специфічні репозиторії

| Репозиторій | Спосіб | Метод | SQL-запитів |
|---|---|---|---|
| [VacancyRepository](src/VacancyCatalog.Dal/Repositories/VacancyRepository.cs) | **Eager Loading** | `GetWithDetailsAsync(id)`: `Include(Company).ThenInclude(Profile)`, `Include(Department)`, `Include(Skills).ThenInclude(Skill)` | **1** (JOIN) |
| [CompanyRepository](src/VacancyCatalog.Dal/Repositories/CompanyRepository.cs) | **Explicit Loading** | `GetWithVacanciesAsync(id, includeVacancies)`: 1-й запит — компанія (з профілем і відділами); 2-й — `Context.Entry(company).Collection(c => c.Vacancies).Query().Include(...).LoadAsync()`, **лише коли `includeVacancies=true`** | **1** або **2** |
| [VacancySkillRepository](src/VacancyCatalog.Dal/Repositories/VacancySkillRepository.cs) | **LINQ to Entities через M:N** | `FindVacanciesBySkillAsync(skillId, minLevel, mandatoryOnly, openOnly, addedSince)`: фільтр за власними полями `VacancySkill`, проєкція полів обох боків (`vs.Vacancy.Company.Name`, `vs.Skill.Name`) у `VacancySkillMatch` | **1** |

Запити позначено `TagWith(...)`, тож у лозі SQL одразу видно, звідки запит: `-- Eager loading: vacancy card`, `-- Explicit loading #1: company`, `-- Explicit loading #2: company vacancies`.

> Рівень навички зберігається рядком, тому `>= Advanced` у SQL порівнював би алфавітно. Множину допустимих рівнів репозиторій обчислює в C# і передає як `IN (...)`.

### 5.3. Unit of Work

[UnitOfWork](src/VacancyCatalog.Dal/UnitOfWork.cs) об'єднує `Vacancies`, `Companies`, `VacancySkills`, `Skills` і `Departments` над **одним** `CatalogDbContext` (Scoped — один на HTTP-запит). Репозиторії лише змінюють стан контексту. Сервіс викликає `SaveChangesAsync()` **один раз** наприкінці операції, і EF Core записує все в одній транзакції: наприклад, вакансію разом з її навичками або компанію з профілем і відділами.

`SaveChangesAsync` також перекладає помилки БД на доменні винятки, щоб гонка двох запитів давала 409, а не 500:

| Помилка SQL Server | Виняток | HTTP |
|---|---|---|
| 2601 / 2627 — порушення UNIQUE (`UX_Vacancies_Slug` тощо) | `ConflictException("duplicate_key")` | 409 |
| 547 — FK / CHECK | `ConflictException("constraint_violation")` | 409 |
| `DbUpdateConcurrencyException` (ROWVERSION) | `ConflictException("concurrency_conflict")` | 409 |

В eShop роль Unit of Work виконує сам DbContext (`OrderingContext : IUnitOfWork`). Тут UoW — окремий клас, щоб BLL взагалі не бачила `DbContext`.

**Контрольна точка:** лог SQL — [docs/lab03/sql-log-eager-explicit.txt](docs/lab03/sql-log-eager-explicit.txt). `GET /api/vacancies/1` виконує **1** команду, `GET /api/companies/3?includeVacancies=true` — **2**. Автоматично те саме перевіряють тести `Eager_loading_uses_one_sql_query` і `Explicit_loading_uses_a_second_query_only_when_needed` (через `DbCommandInterceptor`, що рахує команди).

---

## 6. Частина 3. BLL, DTO, AutoMapper, Web API

* **Сервіси** ([Services](src/VacancyCatalog.Bll/Services)) працюють лише через `IUnitOfWork`. Правила самої сутності перевіряє сутність. Сервіс перевіряє правила, для яких потрібні інші дані з БД: чи існує компанія, чи належить відділ цій компанії, чи існують навички, чи вільний slug.
* **DTO** ([Dtos](src/VacancyCatalog.Bll/Dtos)) — окремі для відповідей (`VacancyListItemDto`, `VacancyDetailsDto`, `CompanyDetailsDto`...) і для запитів (`CreateVacancyDto`, `ChangeSalaryDto`, `VacancyQuery`...).
* **AutoMapper** ([MappingProfiles.cs](src/VacancyCatalog.Bll/Mapping/MappingProfiles.cs)) лише проєкціює сутності в DTO (flattening `Company.Name → CompanyName`). Зворотного мапінгу DTO → сутність навмисно немає: сутності змінюються тільки своїми методами. Тест `AssertConfigurationIsValid()` проходить.
* **Контролери** асинхронні, з атрибутною маршрутизацією, `CancellationToken` і `[ProducesResponseType]` для Swagger. Вони не звертаються до `DbContext` і не містять try/catch.

### Ендпоінти

| Метод і маршрут | Що робить | Коди |
|---|---|---|
| `GET /api/vacancies` | стрічка: пагінація, фільтри, сортування | 200, 400 |
| `GET /api/vacancies/{id}` | картка (eager loading) | 200, 404 |
| `POST /api/vacancies` | створити чернетку (з навичками) | **201 + Location**, 400, 409 |
| `PUT /api/vacancies/{id}` | оновити опис | 200, 400, 404 |
| `PUT /api/vacancies/{id}/salary` | змінити зарплатну вилку | 200, 400, 404, 409 |
| `POST /api/vacancies/{id}/publish` · `/close` | життєвий цикл | **204**, 404, 409 |
| `POST /api/vacancies/{id}/skills` · `DELETE .../skills/{skillId}` | керування рядками M:N | 204, 400, 404, 409 |
| `DELETE /api/vacancies/{id}` | м'яке видалення | 204, 404 |
| `GET /api/companies` | список (друга специфікація, проєкція в SQL) | 200, 400 |
| `GET /api/companies/{id}?includeVacancies=` | компанія (explicit loading) | 200, 404 |
| `POST /api/companies` | компанія + профіль + відділи | 201, 400, 409 |
| `DELETE /api/companies/{id}` | м'яке видалення (без відкритих вакансій) | 204, 404, 409 |
| `GET /api/skills`, `GET /api/skills/{id}`, `POST /api/skills` | довідник навичок | 200, 201, 404, 409 |
| `GET /api/skills/{id}/vacancies` | вакансії за навичкою (LINQ через M:N) | 200, 400, 404 |

**Swagger UI** — `/swagger` у Development, з XML-коментарями з Api і Bll. Enum-и в JSON і в Swagger передаються рядками (`"Remote"`), числові значення відхиляються з 400.

**Контрольна точка:** у Swagger `POST /api/vacancies` повертає 201 + Location, `GET` за Id — 200, повторний `POST` з тим самим `slug` — **409** (`errorCode: "slug_taken"`). Ті самі запити є в [VacancyCatalog.Api.http](src/VacancyCatalog.Api/VacancyCatalog.Api.http).

---

## 7. Частина 4. Сідінг, пагінація, валідація, помилки, Serilog, специфікації

### 7.1. Сідінг — два режими, ідемпотентний

| Режим | Що | Де |
|---|---|---|
| **Модельний (статичний)** | довідники з фіксованими Id: 3 компанії, 3 профілі, 8 відділів, 20 навичок. Потрапляють у міграцію як `InsertData` | `HasData(...)` у конфігураціях; дані — [ReferenceData.cs](src/VacancyCatalog.Dal/Seeding/ReferenceData.cs) |
| **Програмний** | залежні записи: 8 вакансій і 30 рядків `VacancySkills`. Створюються **через доменні методи** (`ChangeSalary`, `AddSkill`, `Publish`, `Close`), тож seed-дані проходять ті самі правила | [CatalogDataSeeder.cs](src/VacancyCatalog.Dal/Seeding/CatalogDataSeeder.cs) |

* **Порядок FK:** спершу довідники (їх вставляє міграція), потім вакансії. Дані ті самі, що в `project2-vacancy-catalog/seed.sql` Лаб. 01; Id вакансій 1..8 збігаються з локальною копією в `HiringDb`.
* **Ідемпотентність:** перед вставкою кожна вакансія перевіряється за природним ключем `slug`, включно з м'яко видаленими. Повторний запуск пише в лог `Seeding finished: 0 vacancies inserted, 8 already present`. Тести `Seeding_is_idempotent` і `Restarting_the_application_does_not_duplicate_seed_data` (двічі запускають застосунок над однією базою) це перевіряють.
* **Сумісність з CI/CD:** міграції й сідінг виконує [DatabaseInitializer](src/VacancyCatalog.Dal/Seeding/DatabaseInitializer.cs) (`IHostedService`) до прийому запитів. Обидва кроки вмикаються конфігурацією `Database:ApplyMigrations` / `Database:Seed`, а в середовищі `Production` сідінг не виконується.

### 7.2. Пагінація, фільтрація, сортування — у SQL

**Запит:** `page` (з 1), `pageSize` (за замовчуванням 20, значення понад 100 обрізаються до 100), `sortBy` + `sortDir` (`asc`|`desc`), фільтри:

| `GET /api/vacancies` | Значення |
|---|---|
| `search` | підрядок у назві вакансії або назві компанії |
| `companyId`, `seniority`, `workMode`, `employmentType`, `city`, `currency`, `isOpen` | точні збіги |
| `minSalary` / `maxSalary` | `SalaryMax ≥ minSalary` / `SalaryMin ≤ maxSalary` |
| `skill` | назва навички — `EXISTS` через M:N |
| `sortBy` | `publishedAt` (за замовчуванням, `desc`), `title`, `salary`, `createdAt` — лише ці поля; інші → 400 |

**Відповідь:** метадані передаються і в тілі, і в заголовках. Тіло: `items`, `totalCount`, `page`, `pageSize`, `totalPages`, `hasNext`, `hasPrevious`. Заголовки: `X-Total-Count`, `X-Total-Pages`, `Link` (`first`/`prev`/`next`/`last`, зберігають решту параметрів запиту).

```http
GET /api/vacancies?page=2&pageSize=5
X-Total-Count: 8
X-Total-Pages: 2
Link: </api/vacancies?pageSize=5&page=1>; rel="first", </api/vacancies?pageSize=5&page=1>; rel="prev", </api/vacancies?pageSize=5&page=2>; rel="last"

{ "items": [ ...3 вакансії... ], "totalCount": 8, "page": 2, "pageSize": 5, "totalPages": 2, "hasNext": false, "hasPrevious": true }
```

**Реалізація:** фільтри, `ORDER BY` (з `ThenBy(Id)` для стабільного порядку між сторінками) і `Skip/Take` збираються в LINQ-вираз **до** `ToListAsync()`. База виконує два запити: `SELECT COUNT(*) ... WHERE ...` і `... ORDER BY ... OFFSET @p ROWS FETCH NEXT @p ROWS ONLY`. Тест `Paging_total_count_is_the_number_of_matching_rows_in_the_database` перевіряє, що `totalCount` дорівнює кількості рядків у БД і що в SQL є `COUNT(*)` та `OFFSET`.

### 7.3. Валідація

| Рівень | Що перевіряє | Де |
|---|---|---|
| DataAnnotations на DTO | прості правила: `[Required]`, `[StringLength]`, `[Range]` | [Dtos](src/VacancyCatalog.Bll/Dtos); автоматично через `[ApiController]` |
| FluentValidation | складні правила: формат slug, зарплатна вилка, допустимі значення enum, унікальність у списку, білий список полів сортування, `page ≥ 1` | [Validators.cs](src/VacancyCatalog.Bll/Validation/Validators.cs) |
| Сервіс (з даними БД) | компанія існує, відділ належить компанії, навички існують → `ValidationException` | сервіси BLL |
| Сутність | інваріанти → `DomainException` | Domain |

Кожне правило описано лише в одному місці. Пакет `FluentValidation.AspNetCore` (автоматична валідація) застарів, тому валідатори реєструються через `AddValidatorsFromAssemblyContaining` і викликаються **явно** в контролері:

```csharp
if (!await this.TryValidateAsync(validator, input, cancellationToken))
    return ValidationProblem(ModelState);      // ValidationProblemDetails, як і для DataAnnotations
```

Порожній `title` → **400** з переліком помилок по полях:

```json
{ "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1", "title": "One or more validation errors occurred.", "status": 400,
  "errors": { "Title": [ "The Title field is required." ] },
  "traceId": "00-9ea1...-01", "correlationId": "9ea1529d185feff24188e954178d43e5" }
```

### 7.4. Централізована обробка помилок (ProblemDetails)

Глобальний [ExceptionToProblemDetailsHandler](src/VacancyCatalog.Api/Infrastructure/ExceptionToProblemDetailsHandler.cs) (`IExceptionHandler` + `AddProblemDetails`) формує всі відповіді з помилками як `application/problem+json` з `traceId`, `correlationId` та `instance`:

| Виняток | HTTP |
|---|---|
| `ValidationException` (BLL) і `FluentValidation.ValidationException` | 400 (`errors` по полях) |
| `EntityNotFoundException` | 404 |
| `ConflictException` (+ `errorCode`) | 409 |
| `DomainException` | 409 |
| будь-що інше | 500 — `detail` з типом і текстом винятку лише в Development; у Production без внутрішніх подробиць |

Кожен виняток логується **один раз** — в обробнику: 4xx як Warning без stack trace, 5xx як Error з винятком. Контролери й сервіси try/catch не мають. Починаючи з .NET 10, middleware не дублює запис для винятків, які обробив `IExceptionHandler`.

### 7.5. Логування — Serilog

* Serilog замінює стандартні провайдери (`AddSerilog`), а конфігурація лежить у розділі `"Serilog"` [appsettings.json](src/VacancyCatalog.Api/appsettings.json). Будь-яке значення можна перевизначити змінною оточення, наприклад `Serilog__MinimumLevel__Default=Debug`.
* **Sinks:** Console (читабельний шаблон із `CorrelationId`) і File — `logs/vacancy-catalog-<дата>.json` у структурованому форматі `CompactJsonFormatter`, щоденна ротація, 7 файлів. Через `writeToProviders: true` події також ідуть в OpenTelemetry → вкладка Structured logs в Aspire Dashboard.
* **Рівні:** `Information` за замовчуванням, `Warning` для `Microsoft.*` і `System.*`. У Development `Microsoft.EntityFrameworkCore.Database.Command = Information` — це SQL-команди EF Core для перевірки eager/explicit. Там же увімкнено `SensitiveDataLogging`: значення параметрів видно лише в розробці.
* **Властивості:** [CorrelationIdMiddleware](src/VacancyCatalog.Api/Infrastructure/CorrelationIdMiddleware.cs) додає до кожного запису `CorrelationId` (заголовок `X-Correlation-ID` або TraceId), `UserId` (`anonymous`, доки немає автентифікації) і `RequestPath`. `UseSerilogRequestLogging` пише один підсумковий запис на запит (`HTTP GET /api/vacancies responded 200 in 5.2 ms`) з `QueryString`. Повідомлення структуровані (`"Vacancy {VacancyId} published"`), а не склеєні рядки.

### 7.6. Specification pattern (Ardalis.Specification)

Складні вибірки винесено з сервісів у класи специфікацій ([Specifications](src/VacancyCatalog.Bll/Specifications)). Специфікація описує Where, Include, OrderBy/ThenBy, Skip/Take і Select та не залежить від EF Core: у BLL підключено лише `Ardalis.Specification`, а `Ardalis.Specification.EntityFrameworkCore` — тільки в DAL.

* [VacancyFilterSpec](src/VacancyCatalog.Bll/Specifications/VacancyFilterSpec.cs) — стрічка вакансій. Умовні `Query.Where(expr, condition)`: фільтр додається, лише якщо параметр задано.
* [CompanyListSpec](src/VacancyCatalog.Bll/Specifications/CompanyListSpec.cs) — **друга специфікація з іншими критеріями**, до того ж з проєкцією `Select` у `CompanyListItemDto` (кількість відкритих вакансій рахує SQL). Вона працює через той самий `WithSpecification()` у `GenericRepository` **без жодних змін у репозиторії**. Також `SkillsSpec`, `SkillsByIdsSpec`, `SkillByNameSpec`.

```csharp
// GenericRepository — єдине місце, що знає про EF:
public async Task<IReadOnlyList<T>> ListAsync(ISpecification<T> spec, CancellationToken ct) =>
    await Set.WithSpecification(spec).ToListAsync(ct);
public Task<int> CountAsync(ISpecification<T> spec, CancellationToken ct) =>   // лише критерії, без ORDER BY/OFFSET
    SpecificationEvaluator.Default.GetQuery(Set, spec, evaluateCriteriaOnly: true).CountAsync(ct);
```

Специфікації тестуються **без БД**: `spec.Evaluate(list)` застосовує ті самі критерії до колекції в пам'яті ([SpecificationTests](tests/VacancyCatalog.Tests/Unit/ValidationAndSpecificationTests.cs)).

---

## 8. Тести

```bash
dotnet test tests/VacancyCatalog.Tests          # потрібен запущений Docker (інтеграційні тести)
```

**60 тестів, усі проходять** (і 35 тестів Лаб. 02 у `Recruitment.Tests` — теж).

| Набір | Що перевіряє |
|---|---|
| Unit — домен | правила сутностей: slug, зарплатна вилка, публікація без навичок, повторна публікація/закриття, дубль навички, видалення компанії з відкритими вакансіями, профіль 1:1 |
| Unit — валідація й специфікації | FluentValidation (slug, вилка, enum, дублікати, сортування); `VacancyFilterSpec` у пам'яті: порядок, фільтри, пагінація |
| Unit — сервіси (Moq) | дубль slug → `ConflictException` без `SaveChanges`; неіснуюча компанія/навичка → 400; 404; `SaveChanges` рівно один раз; `totalCount` з БД |
| Unit — модель і архітектура | **міграції відповідають моделі** (`HasPendingModelChanges() == false`); складений ключ, CHECK, фільтровані індекси, NO ACTION; AutoMapper; API не залежить від DAL/EF, BLL — від EF, Domain — ні від чого |
| API (`WebApplicationFactory`, моки сервісів) | 201 + Location; 400 по полях (DataAnnotations і FluentValidation); числовий enum → 400; 404/409 ProblemDetails з `errorCode`; 204; заголовки пагінації; 500 без деталей у Production; `swagger.json` |
| Інтеграційні (SQL Server у Testcontainers, схема — **міграціями**) | схема й HasData; ідемпотентний сідінг; **eager = 1 запит, explicit = 1/2 запити**; M:N за власними полями; `totalCount` = рядки в БД, `COUNT(*)` + `OFFSET` у SQL; фільтр за навичкою + сортування за зарплатою; UNIQUE → `ConflictException`; CHECK → 547; м'яке видалення звільняє slug; наскрізно через HTTP: 201 → 409 → пагінація → publish 204/409 → 404; перезапуск застосунку не дублює seed |

---

## 9. Що здається / знімки екрана

| Вимога | Де |
|---|---|
| Посилання на репозиторій, README з інструкцією запуску й міграцій | https://github.com/NatalieShostak6/Recruitment2, гілка `lab-03`; розділи [1](#1-швидкий-старт) і [2](#2-міграції-ef-core) |
| Папка Migrations з початковою міграцією й SQL-скрипт | [src/VacancyCatalog.Dal/Migrations](src/VacancyCatalog.Dal/Migrations), [InitialCreate.sql](src/VacancyCatalog.Dal/Migrations/Scripts/InitialCreate.sql) |
| Фрагмент логу з SQL для eager і explicit loading | [docs/lab03/sql-log-eager-explicit.txt](docs/lab03/sql-log-eager-explicit.txt) + знімок нижче |
| Демонстрація на занятті | `bash scripts/demo-lab03.sh` ([скрипт](scripts/demo-lab03.sh)): фільтрація й сортування, пагінація, 400, 404, повторне створення з тим самим slug → 409, бізнес-правила → 409 |

**Знімки екрана** (файли в [docs/lab03](docs/lab03)):

Swagger з ендпоінтами:

![Swagger — ендпоінти](docs/lab03/swagger.png)

Відповідь з пагінацією (`GET /api/vacancies?page=2&pageSize=5`):

![Відповідь з пагінацією](docs/lab03/pagination.png)

Відповідь 400 з помилками валідації (`POST /api/vacancies` з порожнім `title`):

![400 — помилки валідації](docs/lab03/validation-400.png)

Лог SQL-запитів: eager (1 запит) і explicit (2 запити):

![Лог SQL — eager і explicit loading](docs/lab03/sql-log.png)

---

## 10. Робота з Git

* `main` — стабільна гілка; Лаб. 02 уже злита в неї (PR #1).
* `lab-03` відгалужена від кінця `lab-02`, бо Лаб. 03 продовжує те саме рішення (спільні AppHost і ServiceDefaults). Feature-гілки вливаються в `lab-03` через `merge --no-ff`, тож в історії видно кожну частину роботи:
  `feature/ef-model` (Ч. 1) → `feature/ef-repositories` (Ч. 2) → `feature/catalog-api` (Ч. 3–4) → `feature/catalog-tests` → `feature/lab03-docs`.
* Система перевірки бере коміти від точки відгалуження від `main` до кінця `lab-03`. Оскільки `lab-02` уже в `main`, діапазон `main..lab-03` містить лише коміти Лаб. 03. Pull Request `lab-03 → main` відкривається після здачі.

---

## 11. Відповідність критеріям приймання

| Критерій | Де / як перевірити |
|---|---|
| Сутності з ключами, зв'язками й обмеженнями (Code First + Fluent API); конфігурації централізовано в `OnModelCreating`; M:N з проміжною сутністю | §4; [Configurations](src/VacancyCatalog.Dal/Configurations), `ApplyConfigurationsFromAssembly`; `VacancySkill`; тест `Model_has_composite_key_check_constraints_and_unique_indexes` |
| Міграції, ідемпотентний сідінг, коректне застосування змін у БД | §2, §7.1; тести `Migrations_are_up_to_date_with_the_model`, `Seeding_is_idempotent`, `Restarting_the_application_does_not_duplicate_seed_data` |
| Async Generic Repository, 3 специфічні репозиторії (eager, explicit, LINQ M:N), Unit of Work | §5; тести `Eager_loading_uses_one_sql_query`, `Explicit_loading_uses_a_second_query_only_when_needed`, `Many_to_many_query_filters_by_link_fields` |
| Сервіси BLL, DTO, AutoMapper; контролери не звертаються до DbContext | §6; тести `Api_does_not_depend_on_Dal_or_EF_Core`, `Bll_works_through_repositories_not_EF_Core`, `AutoMapper_configuration_is_valid` |
| Асинхронні контролери, коректні коди (200/201/204/400/404/409), Swagger | §6, таблиця ендпоінтів; `/swagger`; API-тести |
| Пагінація, фільтрація, сортування — у SQL | §7.2; тести `Paging_total_count_is_the_number_of_matching_rows_in_the_database`, `Filtering_by_skill_and_sorting_by_salary_run_in_sql` |
| DataAnnotations + FluentValidation → ValidationProblemDetails | §7.3; тести `Empty_title_returns_400_with_field_errors_before_reaching_the_service`, `FluentValidation_errors_are_returned_as_validation_problem_details` |
| Централізована обробка помилок (ProblemDetails) | §7.4 |
| Serilog зі структурованими властивостями | §7.5; [docs/lab03/sql-log-eager-explicit.txt](docs/lab03/sql-log-eager-explicit.txt) |
| Specification pattern; друга специфікація працює без змін у репозиторії | §7.6; `CompanyListSpec` через той самий `WithSpecification()` |

**Самоперевірка з методички:** eager — 1 запит, explicit — 2 ✔; POST з порожнім `title` → 400 з помилками по полях, а не 500 ✔; повторний slug → 409, неіснуючий Id → 404 у ProblemDetails ✔; `page=2&pageSize=5` → `totalCount` = усі записи в БД ✔; повторний запуск не дублює seed ✔; друга специфікація працює через той самий `WithSpecification()` ✔.

---

## 12. Відповіді на контрольні питання

**Чим Code-First відрізняється від Database-First? Яку роль відіграють міграції?** У Database-First база проєктується першою (як скрипти в Лаб. 01), а класи генеруються з неї. У Code-First джерело правди — C#-модель і Fluent API, а схема генерується з них. Міграції — це версійовані кроки зміни схеми, що лежать у Git поруч із кодом. Кожна міграція порівнює модель зі знімком (`ModelSnapshot`) і містить `Up`/`Down`. Таблиця `__EFMigrationsHistory` показує, що вже застосовано. Тому базу можна відтворити або оновити в будь-якому середовищі однією командою чи ідемпотентним SQL-скриптом.

**Навіщо окремі класи `IEntityTypeConfiguration<T>`?** `OnModelCreating` з шістьма сутностями, індексами, CHECK і HasData швидко розрісся б на сотні рядків. Окремий клас на сутність легко знайти, рев'ювити й змінювати. Сутність лишається чистою від атрибутів сховища. `ApplyConfigurationsFromAssembly` підключає всі конфігурації однаково, без ризику забути одну.

**Чому для M:N іноді потрібна явна проміжна сутність?** Автоматичне M:N (skip-навігації) створює таблицю лише з двома FK. Коли зв'язок має власні дані (`RequiredLevel`, `IsMandatory`, `AddedAt` у `VacancySkill`), потрібна сутність, у якої ці поля можна читати, фільтрувати й оновлювати. Саме так працює запит «де Docker потрібен на рівні Advanced+».

**Чим Eager Loading відрізняється від Explicit Loading?** Eager (`Include`) завантажує пов'язані дані тим самим запитом через JOIN, одразу й завжди: 1 запит. Він доречний, коли дані точно потрібні (картка вакансії). Explicit (`Entry(...).Collection(...).LoadAsync()`) — окремий запит пізніше і лише за потреби: 1 або 2 запити. Він доречний, коли пов'язані дані потрібні не завжди або їх багато (вакансії компанії за `includeVacancies=true`).

**Чому `SaveChangesAsync()` викликається один раз у Unit of Work?** Тоді всі зміни бізнес-операції (вакансія + її навички, компанія + профіль + відділи) записуються в одній транзакції: або всі, або жодної. Якби кожен репозиторій зберігав сам, помилка на другому кроці лишила б у БД половину операції, а зайві круги до сервера додали б затримки.

**Чому бізнес-правила краще реалізовувати методами сутності?** Відкритий setter дозволяє будь-якому коду записати `SalaryMin = -5` або `IsOpen = true` для вакансії без навичок. Метод (`ChangeSalary`, `Publish`) — єдиний шлях змінити стан, і він завжди перевіряє інваріант. Правило записано в одному місці й діє однаково для API, сідера й тестів.

**Чому пагінацію й фільтрацію треба виконувати до `ToListAsync()`?** До `ToListAsync()` це `IQueryable`: EF перетворює `Where/OrderBy/Skip/Take` на SQL, і база повертає лише потрібну сторінку. Після `ToListAsync()` уся таблиця вже завантажена в пам'ять, а далі LINQ to Objects. На великих таблицях це пам'ять, мережа й час, а ще неможливо використати індекси.

**Яка різниця між DataAnnotations і FluentValidation? Чому обидва?** DataAnnotations — атрибути на DTO для простих декларативних правил: обов'язковість, довжина, діапазон. Їх автоматично перевіряє `[ApiController]`, і вони видні в Swagger. FluentValidation — окремі класи для складних і залежних правил (формат slug, `Min ≤ Max`, валідний enum, унікальність у списку), які легко тестувати. Кожне правило описано лише в одному з двох місць.

**Чому FluentValidation рекомендує ручну валідацію?** Автоматична інтеграція з конвеєром MVC (`FluentValidation.AspNetCore`) застаріла: вона прихована, синхронна, погано підтримує асинхронні правила й не працює з Minimal API. Явний виклик `validator.ValidateAsync(...)` видно в коді, він асинхронний, і ним можна керувати: коли валідувати і як сформувати відповідь.

**Що таке ідемпотентний сідінг і що станеться, якщо запустити його двічі?** Ідемпотентний сідінг дає той самий результат при будь-якій кількості запусків. Тут кожна вакансія перевіряється за `slug` перед вставкою, а довідники вставляє міграція рівно один раз. Повторний запуск у CI/CD нічого не змінить (`0 vacancies inserted`). Неідемпотентний сідінг створив би дублікати або впав би на UNIQUE-індексі й зупинив розгортання.

**Які переваги дає Specification pattern?** Критерії вибірки стають іменованим класом, який можна перевикористати (той самий об'єкт для сторінки й для `COUNT`) і протестувати без БД (`Evaluate` у пам'яті). Сервіс лишається коротким, а репозиторій не росте новим методом під кожен фільтр: нова специфікація працює через той самий `WithSpecification()`.
