# Recruitment — Talent Profiles API (Практичне заняття №4)

**Тема:** ASP.NET. Clean Architecture при розробці веб-додатків на базі MongoDB, принципі CQRS та патерні Mediator.

**Що це:** мікросервіс контексту **Talent Profiles** на MongoDB-базі **Проєкту №3** з Лаб. 01 (`talent_profiles`): резюме кандидатів і нотатки інтерв'юерів за раундами співбесід. Він побудований за Clean Architecture і має чотири шари з правильним напрямком залежностей. Кожна операція API — окрема команда чи запит MediatR. Некоректні дані відсіюють pipeline behaviors ще до обробника. Документи в MongoDB мають ту саму структуру, що й у Лаб. 01.

> Попередні роботи живуть у тому самому рішенні й запускаються тією ж командою:
> Лаб. 01 — [docs/lab01-databases.md](lab01-databases.md);
> Лаб. 02 (Hiring API, ADO.NET + Dapper) — [docs/lab02-hiring-api.md](lab02-hiring-api.md);
> Лаб. 03 (Vacancy Catalog API, EF Core) — [docs/lab03-vacancy-catalog.md](lab03-vacancy-catalog.md).

---

## Зміст

1. [Швидкий старт](#1-швидкий-старт)
2. [Схема шарів](#2-схема-шарів)
3. [Частина 1. Структура рішення й пакети](#3-частина-1-структура-рішення-й-пакети)
4. [Частина 2. Домен: сутності й Value Objects](#4-частина-2-домен-сутності-й-value-objects)
5. [Частина 3. CQRS з MediatR](#5-частина-3-cqrs-з-mediatr)
6. [Частина 4. Pipeline Behaviors](#6-частина-4-pipeline-behaviors)
7. [Частина 5. Інфраструктура MongoDB](#7-частина-5-інфраструктура-mongodb)
8. [Частина 6. Web API, AutoMapper, пагінація](#8-частина-6-web-api-automapper-пагінація)
9. [Частина 7. Обробка помилок і валідація](#9-частина-7-обробка-помилок-і-валідація)
10. [Частина 8. Сідінг, індекси, конфігурація](#10-частина-8-сідінг-індекси-конфігурація)
11. [Тести](#11-тести)
12. [Що здається](#12-що-здається)
13. [Робота з Git](#13-робота-з-git)
14. [Відповідність критеріям приймання](#14-відповідність-критеріям-приймання)
15. [Відповіді на контрольні питання](#15-відповіді-на-контрольні-питання)

---

## 1. Швидкий старт

### 1.1. Вимоги

| Що | Версія | Перевірка |
|---|---|---|
| .NET SDK | 10.0 | `dotnet --list-sdks` |
| Docker Desktop | запущений | `docker info` |
| Довірений dev-сертифікат HTTPS | — | `dotnet dev-certs https --trust` (один раз) |
| MongoDB Compass або mongosh | будь-яка | для перегляду документів і індексів |

### 1.2. Запуск однією командою (Aspire)

```bash
git clone https://github.com/NatalieShostak6/Recruitment2.git
cd Recruitment2
git checkout lab-04
dotnet run --project src/Recruitment.AppHost
```

Aspire піднімає контейнери SQL Server і **MongoDB** та запускає всі три API. Сервіс **`talent-profiles-api`** отримує рядок підключення `ConnectionStrings__TalentProfilesDb` (база `talent_profiles`). Ще до прийому запитів він створює колекції з JSON Schema й індекси, а потім наповнює порожні колекції документами Лаб. 01. У рядку `talent-profiles-api` в Aspire Dashboard є посилання **Swagger UI** (`https://localhost:7174/swagger`). Рядок підключення до MongoDB для Compass (з логіном і паролем, які згенерував Aspire) видно в деталях ресурсу `talent-profiles-api` — змінна оточення `ConnectionStrings__TalentProfilesDb`.

### 1.3. Запуск без Aspire (MongoDB з `docker-compose.yml` Лаб. 01)

```bash
docker compose up -d mongo                                   # MongoDB 7 на localhost:27017
dotnet run --project src/TalentProfiles.WebApi --launch-profile https
# Swagger: https://localhost:7174/swagger    Compass: mongodb://localhost:27017 → база talent_profiles
```

У Development ([appsettings.Development.json](../src/TalentProfiles.WebApi/appsettings.Development.json)) сервіс працює з базою `talent_profiles`, тобто з тією самою, яку створює скрипт Лаб. 01:

* **скрипт Лаб. 01 уже запускали** → сервіс бере наявні дані. Індекси з тими самими іменами вже є («all indexes already exist»), сідінг пропускається («collection already has data»);
* **база порожня** → сервіс сам створює колекції з валідаторами, індекси й seed-документи.

Окрему базу можна задати змінною оточення: `MongoDb__DatabaseName=talent_profiles_demo`.

### 1.4. Ліцензійний ключ MediatR / AutoMapper (необов'язково)

MediatR 13+ і AutoMapper 15+ розповсюджує Lucky Penny Software; обидва покриває один безкоштовний Community-ключ. Без ключа все працює, лише в лог пишеться попередження `You do not have a valid license key ... This is allowed for development and testing scenarios`. Ключ не комітиться:

```bash
dotnet user-secrets init --project src/TalentProfiles.WebApi
dotnet user-secrets set "LuckyPenny:LicenseKey" "<ключ>" --project src/TalentProfiles.WebApi
```

### 1.5. Демонстрація і запити

* `bash scripts/demo-lab04.sh` ([скрипт](../scripts/demo-lab04.sh)) проходить усі сценарії заняття. Справжній вивід — у [docs/lab04/demo-output.txt](lab04/demo-output.txt).
* [TalentProfiles.WebApi.http](../src/TalentProfiles.WebApi/TalentProfiles.WebApi.http) — ті самі запити для REST Client у VS Code / Visual Studio / Rider.

---

## 2. Схема шарів

**Правило залежностей:** залежності спрямовані лише всередину. Domain не знає ні про що. Application знає лише про Domain. Infrastructure **реалізує** інтерфейси, оголошені в Domain та Application. WebApi посилається на Infrastructure лише заради `AddInfrastructure()` під час старту.

```mermaid
flowchart TB
    WebApi["<b>TalentProfiles.WebApi</b> — Presentation<br/>контролери, DI, ProblemDetails, Swagger"]
    Infra["<b>TalentProfiles.Infrastructure</b> — Persistence<br/>MongoDbContext, BsonClassMap, репозиторії,<br/>читальні запити, індекси, сідінг"]
    App["<b>TalentProfiles.Application</b> — Use Cases<br/>команди й запити MediatR, валідатори,<br/>pipeline behaviors, DTO, IResumeQueries"]
    Domain["<b>TalentProfiles.Domain</b> — Core<br/>Resume, InterviewNote, Value Objects,<br/>DomainException, IResumeRepository"]

    WebApi -->|"ISender.Send(команда/запит)"| App
    WebApi -.->|"лише AddInfrastructure() на старті"| Infra
    Infra -.->|"реалізує IResumeQueries, IInterviewNoteQueries"| App
    Infra -.->|"реалізує IResumeRepository, IInterviewNoteRepository"| Domain
    App --> Domain
```

Шлях одного запиту:

```text
HTTP → ResumesController ──ISender.Send──► LoggingBehavior → UnhandledExceptionBehavior → ValidationBehavior → PerformanceBehavior
                                                                                         │ (некоректно → 400, далі не йде)
                                                                                         ▼
                              Command handler ──► IResumeRepository (Domain)  ──► ResumeRepository (Infrastructure) ──► MongoDB
                              Query handler   ──► IResumeQueries (Application) ──► ResumeQueries (проєкції, aggregation)  ──► MongoDB
```

| Проєкт | Посилається на | NuGet |
|---|---|---|
| `TalentProfiles.Domain` | — | `MongoDB.Bson` (лише тип `ObjectId`) |
| `TalentProfiles.Application` | Domain | `MediatR`, `FluentValidation`, `FluentValidation.DependencyInjectionExtensions`, `AutoMapper` |
| `TalentProfiles.Infrastructure` | Application, Domain | `MongoDB.Driver`, `MongoDB.Bson`, `Microsoft.Extensions.Options.ConfigurationExtensions` |
| `TalentProfiles.WebApi` | Application, Infrastructure, ServiceDefaults | `Swashbuckle.AspNetCore`, `Serilog.AspNetCore`, `AspNetCore.HealthChecks.MongoDb` |

Ці правила перевіряють тести на скомпільованих збірках ([ArchitectureTests.cs](../tests/TalentProfiles.Tests/Unit/ArchitectureTests.cs)): Domain не посилається на жоден шар і з MongoDB знає лише `MongoDB.Bson`; Application — лише на Domain і не бачить `MongoDB.Driver`; контролери не залежать від репозиторіїв і MongoDB.

---

## 3. Частина 1. Структура рішення й пакети

```text
src/
├── TalentProfiles.Domain/
│   ├── Common/          BaseEntity (Id: ObjectId, CreatedAt, UpdatedAt, Version), ValueObject, Guard
│   ├── Entities/        Resume, InterviewNote
│   ├── ValueObjects/    Email, Interviewer, Skill, ContactInfo, InterviewScores, Comment
│   ├── Enums/           CandidateSource, SkillLevel, InterviewStage, Recommendation
│   ├── Exceptions/      DomainException, ConflictException
│   └── Interfaces/      IResumeRepository, IInterviewNoteRepository
├── TalentProfiles.Application/
│   ├── Common/
│   │   ├── Behaviors/   LoggingBehavior, UnhandledExceptionBehavior, ValidationBehavior, PerformanceBehavior
│   │   ├── Interfaces/  IResumeQueries, IInterviewNoteQueries
│   │   ├── Messaging/   ICommand, ICommand<T>, IQuery<T>, IContainsPersonalData
│   │   ├── Models/      PagedResult<T>, CursorPage<T>
│   │   ├── Mappings/    MappingProfile (AutoMapper), AdditionalDataConverter
│   │   ├── Validation/  MustBeObjectId, MustBeValidVersion
│   │   └── Exceptions/  NotFoundException, ExceptionLogging
│   ├── Resumes/         Commands/{Create,Update,Delete}Resume, {Add,Remove}ResumeSkill;
│   │                    Queries/GetResumeById, GetResumesList, GetTopSkills; DTO і вхідні моделі
│   ├── InterviewNotes/  Commands/{Create,Update,Delete}InterviewNote, AddInterviewComment;
│   │                    Queries/GetInterviewNoteById, GetInterviewNotesList, GetVacancyInterviewStats
│   └── DependencyInjection.cs      AddApplication()
├── TalentProfiles.Infrastructure/
│   ├── Persistence/     MongoDbOptions, MongoDbContext, MongoMappings (BsonClassMap),
│   │                    Serializers/ (Email, ContactInfo, InterviewScores), Repositories/, Queries/
│   ├── Seeding/         IndexCreationService, CollectionSchemas, DataSeeding (IDataSeeder, сідери),
│   │                    Data/resumes.json, Data/interviewNotes.json (Extended JSON з Лаб. 01)
│   └── DependencyInjection.cs      AddInfrastructure()
└── TalentProfiles.WebApi/
    ├── Controllers/     ApiControllerBase (ISender, ETag), ResumesController, InterviewNotesController
    ├── Contracts/       тіла запитів PUT/POST, ApiMappingProfile (запит → команда)
    ├── ErrorHandling/   ProblemDetailsExceptionHandler (IExceptionHandler)
    ├── Http/            ETags (If-Match), CorrelationIdMiddleware
    ├── Program.cs
    └── appsettings.json, appsettings.{Development,Staging,Production}.json
tests/TalentProfiles.Tests/   Unit/, Integration/, Api/, Support/
```

Проєкти створено командами з методички (`dotnet new classlib` ×3, `dotnet new webapi --use-controllers`, `dotnet add ... reference`). Версії: MediatR **15.0.0**, FluentValidation **12.2.0**, AutoMapper **17.0.0**, MongoDB.Driver/Bson **3.14.1**. Окремий пакет `MediatR.Extensions.Microsoft.DependencyInjection` не потрібен: `AddMediatR()` вбудований у MediatR з версії 12.

Поза новими проєктами змінено лише [AppHost.cs](../src/Recruitment.AppHost/AppHost.cs) (контейнер MongoDB + `talent-profiles-api`) і `Recruitment.sln`. README Лаб. 03 перенесено в [docs/lab03-vacancy-catalog.md](lab03-vacancy-catalog.md).

**Контрольна точка:** рішення збирається без попереджень; `TalentProfiles.Domain.csproj` не має жодного `ProjectReference` (тест `Domain_references_no_other_layer_and_only_the_bson_types_of_mongodb`).

---

## 4. Частина 2. Домен: сутності й Value Objects

### 4.1. Сутності

| Сутність | Колекція | Що моделює | Інваріанти (порушення → `DomainException`) |
|---|---|---|---|
| [Resume](../src/TalentProfiles.Domain/Entities/Resume.cs) | `resumes` | кандидат (`candidateId` з HiringDb), джерело, заголовок, контакти, масив `skills`, теги | `candidateId > 0`; є ім'я; **щонайменше одна навичка**; назви навичок унікальні без урахування регістру; ≤ 50 навичок; теги в нижньому регістрі без повторів |
| [InterviewNote](../src/TalentProfiles.Domain/Entities/InterviewNote.cs) | `interviewNotes` | раунд співбесіди: посилання на заявку/вакансію (інші БД, без FK) і на резюме (`resumeId`), денормалізована `vacancyTitle`, вкладені `interviewer`, `scores`, масив `comments` | раунд 1–10; рекомендація з переліку; **StrongHire лише з total ≥ 8**; ≤ 100 коментарів |

Обидві сутності успадковують [BaseEntity](../src/TalentProfiles.Domain/Common/BaseEntity.cs): `Id` (ObjectId, генерується в застосунку, тому відомий ще до вставки), `CreatedAt`, `UpdatedAt`, `Version` для оптимістичної конкурентності.

Інкапсуляція: усі setter-и приватні. Колекції — приватні поля `_skills`, `_comments`, а назовні лише `IReadOnlyList`. Стан змінюють тільки методи `UpdateProfile`, `AddSkill`, `RemoveSkill`, `Reassess` і `AddComment`. Кожен метод **спершу перевіряє всі правила, а потім змінює стан**, тож відхилена операція не лишає агрегат напівзміненим. Таку помилку в першій версії `Reassess`/`RemoveSkill` знайшли тести; її виправлення — окремий коміт.

**Гнучка схема MongoDB.** Модель описує ключові поля, а решта секцій резюме різна в кожного кандидата (`experience`, `portfolio`, `preferences`, `militaryService`…). Вони зберігаються в `BaseEntity.AdditionalData` (extra elements), тож `ReplaceOne` під час оновлення їх **не стирає**. API віддає їх у полі `additionalSections`.

### 4.2. Value Objects

[ValueObject](../src/TalentProfiles.Domain/Common/ValueObject.cs) порівнює об'єкти за компонентами (`GetEqualityComponents`), як `SeedWork/ValueObject` в eShop. Конкретні VO незмінні, без setter-ів, з валідацією в конструкторі:

| Value Object | У документі | Валідація |
|---|---|---|
| [Interviewer](../src/TalentProfiles.Domain/ValueObjects/Interviewer.cs) — аналог `Author` з методички | `interviewer: { userId, displayName, role }` | обов'язкові userId і displayName |
| [InterviewScores](../src/TalentProfiles.Domain/ValueObjects/InterviewScores.cs) | `scores: { technical: 9, communication: 8, total: 8.5 }` | 1–10 критеріїв, кожна оцінка 0–10; `total` **обчислюється** (середнє, округлене до 0.1, як у всіх документах Лаб. 01) |
| [Skill](../src/TalentProfiles.Domain/ValueObjects/Skill.cs) | елемент `skills: [{ name, years?, level? }]` | досвід 0–60 років; рівень з переліку |
| [ContactInfo](../src/TalentProfiles.Domain/ValueObjects/ContactInfo.cs) | `contact: { phone?, city?, links: { github: … } }` | телефон 7–15 цифр; посилання — абсолютні http(s) URL |
| [Email](../src/TalentProfiles.Domain/ValueObjects/Email.cs) | рядок `candidateEmail` | формат; порівняння без урахування регістру |
| [Comment](../src/TalentProfiles.Domain/ValueObjects/Comment.cs) | елемент `comments: [{ author, text, createdAt }]` | автор і текст обов'язкові |

### 4.3. Доменні інтерфейси

[IResumeRepository](../src/TalentProfiles.Domain/Interfaces/IResumeRepository.cs) й [IInterviewNoteRepository](../src/TalentProfiles.Domain/Interfaces/IInterviewNoteRepository.cs) — сторона **запису**: `GetByIdAsync(ObjectId)`, перевірки існування під асинхронні валідатори (`ExistsForCandidateAsync`, `ExistsAsync(applicationId, round)`), `AddAsync`, `UpdateAsync` (з перевіркою `Version`), `DeleteAsync(id, expectedVersion)`. Пошук за критеріями, агрегації й текстовий пошук винесено на сторону **читання** ([IResumeQueries](../src/TalentProfiles.Application/Common/Interfaces/IResumeQueries.cs) у Application, див. §5.2).

**Контрольна точка:** `Note_with_round_out_of_range_throws_DomainException` і `Score_out_of_range_throws_DomainException` у [DomainTests.cs](../tests/TalentProfiles.Tests/Unit/DomainTests.cs): створення з оцінкою 15 чи раундом 11 кидає `DomainException` без жодного звернення до БД. Domain навіть не має посилання на драйвер MongoDB.

---

## 5. Частина 3. CQRS з MediatR

### 5.1. Команди й запити

Маркерні інтерфейси [ICommand, ICommand\<T\>, IQuery\<T\>](../src/TalentProfiles.Application/Common/Messaging/Messaging.cs) поверх `IRequest`. Кожна операція — окремий record з окремим обробником (поруч, у тій самій папці) і валідатором:

| Команда (запис) | Обробник працює через | Результат |
|---|---|---|
| `CreateResumeCommand` | `IResumeRepository.AddAsync` | Id (рядковий ObjectId) |
| `UpdateResumeCommand`, `AddResumeSkillCommand`, `RemoveResumeSkillCommand` | `GetByIdAsync` → метод сутності → `UpdateAsync` | `ResumeDto` (AutoMapper) |
| `DeleteResumeCommand` | `IInterviewNoteRepository.CountByResumeAsync` → `IResumeRepository.DeleteAsync` | — (409, якщо на резюме посилаються нотатки) |
| `CreateInterviewNoteCommand` | `IInterviewNoteRepository.AddAsync` | Id |
| `UpdateInterviewNoteCommand`, `AddInterviewCommentCommand` | `GetByIdAsync` → `Reassess`/`AddComment` → `UpdateAsync` | `InterviewNoteDto` |
| `DeleteInterviewNoteCommand` | `DeleteAsync` | — |

| Запит (читання) | Обробник працює через | Що робить MongoDB |
|---|---|---|
| `GetResumeByIdQuery`, `GetInterviewNoteByIdQuery` | `IResumeQueries` / `IInterviewNoteQueries` | `find` за `_id` |
| `GetResumesListQuery` | `IResumeQueries.GetListAsync` | `$match` (`$text`, `$elemMatch`, source, tag, `_id < cursor`) → `$sort _id` → `$limit` → `$project` |
| `GetInterviewNotesListQuery` | `IInterviewNoteQueries.GetListAsync` | `$match` → `$facet { items: $sort/$skip/$limit/$project, total: $count }` |
| `GetTopSkillsQuery` | `IResumeQueries.GetTopSkillsAsync` | `$unwind skills` → `$group` → `$sort` → `$limit` |
| `GetVacancyInterviewStatsQuery` | `IInterviewNoteQueries.GetVacancyStatsAsync` | `$group` за вакансією (аналог запиту [7] з Лаб. 01) |

Усі операції асинхронні (async API драйвера).

### 5.2. Сторона читання

Обробники запитів не звертаються до MongoDB напряму, бо Application не залежить від Infrastructure. Вони викликають `IResumeQueries`/`IInterviewNoteQueries`, а реалізації ([ResumeQueries](../src/TalentProfiles.Infrastructure/Persistence/Queries/ResumeQueries.cs), [InterviewNoteQueries](../src/TalentProfiles.Infrastructure/Persistence/Queries/InterviewNoteQueries.cs)) будують aggregation pipeline з `$project` одразу у форму DTO: з бази приходять лише потрібні поля. Наприклад, замість масиву коментарів у списку повертається тільки `commentsCount: { $size: "$comments" }`. Так само в eShop оголошено `IOrderQueries`. Фільтрація, сортування й пагінація виконуються в MongoDB, не в пам'яті.

### 5.3. Реєстрація MediatR

[DependencyInjection.cs](../src/TalentProfiles.Application/DependencyInjection.cs): `AddMediatR` з `RegisterServicesFromAssembly` (обробники знаходяться скануванням), ліцензійним ключем із `LuckyPenny:LicenseKey` і чотирма `AddOpenBehavior` у потрібному порядку (§6). Там же `AddValidatorsFromAssembly`.

---

## 6. Частина 4. Pipeline Behaviors

Порядок `AddOpenBehavior` = порядок виконання; перший — зовнішній:

| # | Behavior | Що робить |
|---|---|---|
| 1 | [LoggingBehavior](../src/TalentProfiles.Application/Common/Behaviors/LoggingBehavior.cs) | структурований лог кожного запиту (`Handling {RequestName} {@Request}`) і результату (`Handled … in N ms`). Якщо валідація відхилила запит: `rejected by validation …, handler was NOT executed: {@ValidationErrors}`. Тіла запитів з персональними даними (`IContainsPersonalData`: email, телефон) не пишуться |
| 2 | [UnhandledExceptionBehavior](../src/TalentProfiles.Application/Common/Behaviors/UnhandledExceptionBehavior.cs) | (ExceptionHandlingBehavior з методички) логує **неочікувані** винятки зі stack trace і назвою запиту; у HTTP-статус їх перетворює глобальний обробник (§9) |
| 3 | [ValidationBehavior](../src/TalentProfiles.Application/Common/Behaviors/ValidationBehavior.cs) | запускає **всі** валідатори FluentValidation (синхронні й асинхронні), збирає помилки разом і кидає `ValidationException`. **Обробник не викликається** |
| 4 | [PerformanceBehavior](../src/TalentProfiles.Application/Common/Behaviors/PerformanceBehavior.cs) | вимірює час самого обробника (тобто роботи з MongoDB); понад 500 мс — `Slow request …` (Warning) |

Кожен виняток логується **один раз**: pipeline позначає записані винятки, і глобальний обробник їх не дублює.

**Валідатори** — для всіх команд і запитів з параметрами (тест `Every_command_and_parameterized_query_has_a_validator`):

* MongoDB-специфічні правила: `MustBeObjectId()` (`ObjectId.TryParse`) для всіх Id і курсорів; версія з If-Match ≥ 0;
* правила по вкладених документах з точними ключами помилок: `Scores.technical`, `Contact.Links.github`, `Skills[0].Years`;
* **асинхронні з запитом до MongoDB** (Частина 7): кандидат ще не має резюме, резюме для нотатки існує, раунд заявки ще вільний. Вони виконуються, лише коли коректні поля, від яких вони залежать.

**Контрольна точка:** команда з оцінкою 15 (аналог «Rating = 10») повертає 400, а в лозі видно, що обробник не виконувався й до MongoDB не пішло жодного `insert`. Нижче — скорочений фрагмент справжнього логу; повний, разом з успішним запитом, де `insert` є, — у [docs/lab04/validation-before-handler.log.txt](lab04/validation-before-handler.log.txt):

```text
[18:14:48 INF] … LoggingBehavior      Handling CreateInterviewNoteCommand {"ApplicationId": 13436, … "Scores": {"technical": 15, …}}
[18:14:48 DBG] … MongoDB.Command      Command started find … "resumes" …            ← асинхронний валідатор: резюме існує?
[18:14:48 DBG] … MongoDB.Command      Command started find … "interviewNotes" …     ← асинхронний валідатор: раунд вільний?
[18:14:49 WRN] … LoggingBehavior      CreateInterviewNoteCommand rejected by validation in 106 ms, handler was NOT executed:
                                      [{"PropertyName": "Scores.technical", "ErrorMessage": "Score 'technical' must be between 0 and 10 (actual: 15)."}]
[18:14:49 INF] … RequestLogging       HTTP POST /api/interview-notes responded 400 in 190.2372 ms
```

Те саме автоматично перевіряє тест `Invalid_command_is_rejected_before_the_handler_and_the_log_says_so`: репозиторій не викликано, у лозі є «handler was NOT executed» і немає «Handled».

---

## 7. Частина 5. Інфраструктура MongoDB

### 7.1. MongoDbContext

[MongoDbContext](../src/TalentProfiles.Infrastructure/Persistence/MongoDbContext.cs) — singleton. Він отримує `MongoDbOptions` через `IOptions`, створює один `MongoClient` (потокобезпечний, сам тримає пул з'єднань) і надає `IMongoCollection<Resume>`/`<InterviewNote>`. Події драйвера йдуть у `ILoggerFactory`: категорія `MongoDB.Command` у Development пише кожну команду до БД.

### 7.2. BSON-серіалізація без атрибутів у домені

Увесь мапінг — у [MongoMappings.cs](../src/TalentProfiles.Infrastructure/Persistence/MongoMappings.cs). Реєструється один раз у `AddInfrastructure()`, до першого звернення до БД:

* **конвенції** (лише для типів `TalentProfiles.*`): camelCase, enum → рядок, null-поля не пишуться, невідомі поля VO ігноруються;
* `BsonClassMap` для `BaseEntity` (`Id` → `_id`, extra elements у приватне поле), `Resume`, `InterviewNote`. Приватні поля `_skills`, `_comments`, `_tags` стають масивами `skills`, `comments`, `tags`. Публічні read-only «вікна» (`Skills`, `Comments`) не мапляться. Агрегат відновлюється через приватний конструктор без параметрів;
* **Value Objects створюються через конструктор** (`MapCreator`). Необов'язкові поля мають default `null`: у Лаб. 01 є навички без `years`;
* **власні серіалізатори** для VO, чия форма в документі не збігається з властивостями: [EmailSerializer](../src/TalentProfiles.Infrastructure/Persistence/Serializers/EmailSerializer.cs) (VO ↔ рядок), [ContactInfoSerializer](../src/TalentProfiles.Infrastructure/Persistence/Serializers/ContactInfoSerializer.cs) (без порожніх `links: {}`), [InterviewScoresSerializer](../src/TalentProfiles.Infrastructure/Persistence/Serializers/InterviewScoresSerializer.cs) (довільні критерії + `total`).

Тест `Every_lab01_document_survives_a_round_trip_through_the_domain_model` проганяє **кожен** документ Лаб. 01 через доменну модель і назад. Набір полів і значення (зокрема `experience`, `to: null`, ObjectId у `latestAssessment`) зберігаються; додається лише `version`.

Поля `candidateId`/`applicationId` C# пише як Int64 (у скрипті Лаб. 01 mongosh записав Int32). JSON Schema `bsonType: "number"` приймає обидва типи, а MongoDB порівнює числа незалежно від типу, тож запити й індекси працюють однаково. Поля `BaseEntity` (`_id`, `createdAt`, `updatedAt`, `version`) у записаних сервісом документах стоять першими: драйвер серіалізує базовий клас раніше за похідний.

### 7.3. Репозиторії й оптимістична конкурентність

[MongoRepository\<T\>](../src/TalentProfiles.Infrastructure/Persistence/Repositories/MongoRepository.cs) оновлює документ так:

```csharp
var expectedVersion = entity.Version;
entity.BumpVersion();
var result = await Collection.ReplaceOneAsync({ _id, version: expectedVersion }, entity);
if (result.MatchedCount == 0) throw new ConflictException(..., "version_conflict");   // хтось змінив документ раніше
```

Документи, створені скриптом Лаб. 01, поля `version` не мають. Для них очікувана версія — 0, і фільтр враховує `version: { $exists: false }` (тест `Lab01_document_without_version_field_can_be_updated_and_keeps_unknown_sections`). Видалення з If-Match так само видаляє лише очікувану версію.

### 7.4. Індекси

Створюються автоматично на старті ([IndexCreationService](../src/TalentProfiles.Infrastructure/Seeding/IndexCreationService.cs)) з **тими самими іменами й параметрами, що й у скрипті Лаб. 01**. Тому на базі Лаб. 01 сервіс отримує від MongoDB «all indexes already exist», а не конфлікт:

| Колекція | Індекс | Для чого |
|---|---|---|
| resumes | `ux_resumes_candidateId` `{ candidateId: 1 }` **unique** | одне резюме на кандидата |
| resumes | `ix_resumes_skill_years` `{ skills.name: 1, skills.years: -1 }` | фільтр «навичка + досвід» (multikey) |
| resumes | `tx_resumes_fulltext` text `{ headline ×5, summary ×1 }`, `default_language: none` | повнотекстовий пошук |
| resumes | `ix_resumes_updatedAt` `{ updatedAt: -1 }` | стрічка нещодавно оновлених |
| interviewNotes | `ux_notes_application_round` `{ applicationId: 1, round: 1 }` **unique** | один запис на раунд заявки |
| interviewNotes | `ix_notes_interviewer` `{ interviewer.userId: 1, createdAt: -1 }` | складений: «мої інтерв'ю, нові спочатку» |
| interviewNotes | `ix_notes_resume_createdAt` `{ resumeId: 1, createdAt: -1 }` (**новий**) | складений: «останні нотатки по резюме» + перевірка перед видаленням резюме |

Справжній вивід `getIndexes()` — [docs/lab04/mongodb-indexes.txt](lab04/mongodb-indexes.txt).

**Контрольна точка:** документ у Compass має структуру Лаб. 01 (camelCase, вкладені `interviewer`, `scores`, `comments`) без внутрішніх полів .NET — [docs/lab04/mongodb-documents.txt](lab04/mongodb-documents.txt) (запит на `_t`/`_extraElements`/`_comments` повертає `[]`).

---

## 8. Частина 6. Web API, AutoMapper, пагінація

### 8.1. Ендпоінти

Контролери ([ResumesController](../src/TalentProfiles.WebApi/Controllers/ResumesController.cs), [InterviewNotesController](../src/TalentProfiles.WebApi/Controllers/InterviewNotesController.cs)) успадковують [ApiControllerBase](../src/TalentProfiles.WebApi/Controllers/ApiControllerBase.cs) з `ISender` і лише передають команди/запити в MediatR:

| Метод і шлях | Операція | Коди |
|---|---|---|
| `GET /api/resumes?skill=&minYears=&search=&source=&tag=&after=&limit=` | список, курсорна пагінація | 200, 400 |
| `GET /api/resumes/{id}` | резюме (ETag = версія) | 200, 400, 404 |
| `GET /api/resumes/stats/top-skills?limit=` | топ навичок | 200 |
| `POST /api/resumes` | створити | 201 + Location, 400, 409 |
| `PUT /api/resumes/{id}` + `If-Match` | оновити «шапку» | 200 + ETag, 400, 404, 409 |
| `POST /api/resumes/{id}/skills` + `If-Match` | додати навичку | 200, 400, 404, 409 |
| `DELETE /api/resumes/{id}/skills/{skillName}` + `If-Match` | прибрати навичку | 200, 400, 404, 409 |
| `DELETE /api/resumes/{id}` + `If-Match` | видалити (409, якщо є нотатки) | 204, 400, 404, 409 |
| `GET /api/interview-notes?resumeId=&applicationId=&vacancyId=&interviewerId=&recommendation=&page=&pageSize=` | список з totalCount | 200, 400 |
| `GET /api/interview-notes/{id}` | нотатка (ETag) | 200, 400, 404 |
| `GET /api/interview-notes/stats/by-vacancy` | статистика по вакансіях | 200 |
| `POST /api/interview-notes` | записати раунд | 201 + Location, 400, 409 |
| `PUT /api/interview-notes/{id}` + `If-Match` | переоцінити раунд | 200 + ETag, 400, 404, 409 |
| `POST /api/interview-notes/{id}/comments` + `If-Match` | додати коментар | 200 + ETag, 400, 404, 409 |
| `DELETE /api/interview-notes/{id}` + `If-Match` | видалити | 204, 400, 404, 409 |

**ETag / If-Match** ([ETags.cs](../src/TalentProfiles.WebApi/Http/ETags.cs)): GET і кожна зміна повертають `ETag: "N"`, де N — версія документа. Клієнт передає її в `If-Match`. Якщо документ уже змінили, відповідь — 409 `version_conflict`. Без If-Match діє захист від гонки всередині запиту (фільтр за `version` у репозиторії). Підтримуються `"3"`, `W/"3"` і `*`; некоректний заголовок дає 400.

### 8.2. AutoMapper

* [MappingProfile](../src/TalentProfiles.Application/Common/Mappings/MappingProfile.cs) (Application): сутність → DTO. `ObjectId` → string, `Email` → рядок, `InterviewScores` → словник + `totalScore`, вкладені `Interviewer`/`Comment`/`Skill`/`ContactInfo`, `Comments.Count` → `commentsCount`, extra elements → `additionalSections` (ObjectId усередині теж стає рядком).
* [ApiMappingProfile](../src/TalentProfiles.WebApi/Contracts/ApiMappingProfile.cs) (WebApi): тіло PUT/POST → команда; `Id` з маршруту й версію з If-Match контролер додає через `with { … }`.
* Реєстрація — у [Program.cs](../src/TalentProfiles.WebApi/Program.cs) з тим самим ключем Lucky Penny; `AssertConfigurationIsValid` — тест `AutoMapper_configuration_is_valid`.

### 8.3. Пагінація й фільтрація

* **Курсорна** (резюме): відповідь `{ items, limit, nextCursor, hasMore }`; наступна сторінка — `?after=<nextCursor>`, тобто `_id < cursor` + сортування за `_id` (ObjectId зростає з часом). Береться `limit + 1` документ, щоб знати, чи є продовження. Вартість не залежить від номера сторінки.
* **За номером сторінки** (нотатки): `{ items, page, pageSize, totalCount, totalPages, hasNextPage }`. Сторінку й `totalCount` рахує **один** pipeline з `$facet`.
* Фільтри — `$match` в MongoDB. `skill` + `minYears` використовують `$elemMatch`, тобто обидві умови стосуються **одного** елемента масиву (без нього кандидат із «C# 2 роки + Docker 5 років» пройшов би фільтр «C# ≥ 5»). Повнотекстовий пошук іде через text-індекс; сортування підкріплене складеними індексами.

**Контрольна точка:** `POST` повертає `201` + `Location: https://localhost:7174/api/interview-notes/6b0afdf9f54c5ba3ff47254a` і тіло `{"id":"6b0afdf9f54c5ba3ff47254a"}` — рядковий ObjectId, а не сирий BSON. `/swagger` показує всі 15 операцій.

---

## 9. Частина 7. Обробка помилок і валідація

Глобальний [ProblemDetailsExceptionHandler](../src/TalentProfiles.WebApi/ErrorHandling/ProblemDetailsExceptionHandler.cs) (`IExceptionHandler` + `AddProblemDetails`) перетворює кожен виняток на ProblemDetails (RFC 9457) з `traceId` і `correlationId`:

| Виняток | HTTP | Приклад |
|---|---|---|
| `ValidationException` (FluentValidation) | **400**, `errors` по полях | `{"errors":{"Scores.technical":["Score 'technical' must be between 0 and 10 (actual: 15)."]}}` |
| `DomainException` | **400** «Business rule violation.» | `StrongHire requires a total score of at least 8 (actual: 6).` |
| `NotFoundException` | **404** | `InterviewNote '650000000000000000009999' was not found.` |
| `ConflictException` (у т. ч. конфлікт версій) | **409** + `errorCode` | `version_conflict`, `resume_has_interview_notes` |
| `MongoWriteException` / `MongoBulkWriteException` з **DuplicateKey** | **409** + `errorCode: duplicate_key`, `index` | `A document with the same unique key already exists (ux_notes_application_round).` |
| інша `MongoWriteException` (напр. JSON Schema, код 121) | **400** | `MongoDB write error 121 (Uncategorized).` |
| `MongoConnectionException`, таймаут вибору сервера | **503** + `Retry-After: 5` | `The database is temporarily unavailable.` |
| будь-що інше | **500** | деталі лише в Development |

Для DuplicateKey у відповідь іде лише **назва індексу**: значення ключа з повідомлення MongoDB (`dup key: {…}`) можуть містити дані, яким не місце в API.

Обов'язковість полів перевіряє лише FluentValidation (`SuppressImplicitRequiredAttributeForNonNullableReferenceTypes`), тому всі помилки приходять разом і в одному форматі. Повідомлення валідатора англійською незалежно від мови ОС сервера.

**Контрольна точка** (справжні відповіді — [docs/lab04/demo-output.txt](lab04/demo-output.txt)):

* повторний запис того самого раунду тієї самої заявки → **400** від асинхронного валідатора (`Round 1 of application … already has an interview note.`);
* якщо два запити проскочать перевірку одночасно або нотатку переносять на зайнятий раунд через PUT → **409** від unique-індексу, а не 500;
* повторне резюме того самого кандидата → **400** (`Candidate 1 already has a resume.`), за гонки — **409** від `ux_resumes_candidateId`;
* неіснуючий Id → **404**, некоректний ObjectId → **400**.

---

## 10. Частина 8. Сідінг, індекси, конфігурація

**Сідінг** ([DataSeeding.cs](../src/TalentProfiles.Infrastructure/Seeding/DataSeeding.cs)): інтерфейс `IDataSeeder`, по реалізації на колекцію (`ResumeSeeder`, `InterviewNoteSeeder`; порядок — резюме, потім нотатки). Seed-дані — Extended JSON ([resumes.json](../src/TalentProfiles.Infrastructure/Seeding/Data/resumes.json), [interviewNotes.json](../src/TalentProfiles.Infrastructure/Seeding/Data/interviewNotes.json)), **експортовані `mongoexport` з бази, яку створив скрипт Лаб. 01**: ті самі документи, ObjectId і гнучка схема. Кожен документ проходить через доменну модель (BsonClassMap) і вставляється одним `InsertManyAsync`. **Ідемпотентність:** якщо колекція не порожня, сідер нічого не робить, тож повторний запуск не дублює дані (тест `Seeding_is_idempotent_and_restarting_does_not_duplicate_data`).

**Колекції й індекси**: `IndexCreationService` (`IHostedService`) створює відсутні колекції з тими самими JSON Schema валідаторами, що й Лаб. 01 ([CollectionSchemas.cs](../src/TalentProfiles.Infrastructure/Seeding/CollectionSchemas.cs), `validationLevel: moderate`), і всі індекси (§7.4). Hosted services стартують по черзі, тому індекси (зокрема unique) з'являються раніше за дані.

**Конфігурація** — секція `MongoDb` ([MongoDbOptions](../src/TalentProfiles.Infrastructure/Persistence/MongoDbOptions.cs)), окремо для кожного середовища:

| Файл | ConnectionString | DatabaseName | Seed |
|---|---|---|---|
| [appsettings.json](../src/TalentProfiles.WebApi/appsettings.json) | `mongodb://localhost:27017/?maxPoolSize=50&serverSelectionTimeoutMS=5000` | `talent_profiles` | false |
| [appsettings.Development.json](../src/TalentProfiles.WebApi/appsettings.Development.json) | те саме (MongoDB з docker-compose) | `talent_profiles` | true |
| [appsettings.Staging.json](../src/TalentProfiles.WebApi/appsettings.Staging.json) | `mongodb://mongo-staging:27017/?maxPoolSize=50&serverSelectionTimeoutMS=5000` | `talent_profiles_staging` | true |
| [appsettings.Production.json](../src/TalentProfiles.WebApi/appsettings.Production.json) | **порожній** — лише зі змінної `MongoDb__ConnectionString` / секретів | `talent_profiles` | false |

Пул з'єднань і таймаути задаються параметрами рядка підключення. Під Aspire замість `MongoDb:ConnectionString` береться `ConnectionStrings:TalentProfilesDb`, а ім'я бази — з самого URL. Порожній рядок підключення зупиняє старт одразу (`ValidateOnStart`), а не на першому запиті. **Health check** MongoDB (`AspNetCore.HealthChecks.MongoDb`, ping) входить у `/health` разом із перевірками ServiceDefaults.

**Контрольна точка:** `db.reviews.getIndexes()` з методички тут — `db.resumes.getIndexes()` і `db.interviewNotes.getIndexes()`. Вони показують усі створені індекси, а не лише `_id_` ([docs/lab04/mongodb-indexes.txt](lab04/mongodb-indexes.txt)). Повторний запуск не дублює seed-дані.

---

## 11. Тести

```bash
dotnet test tests/TalentProfiles.Tests      # потрібен запущений Docker (MongoDB 7 у Testcontainers)
```

**93 тести, усі проходять.** Тести Лаб. 02 (35) і Лаб. 03 (60) теж проходять: `dotnet test Recruitment.sln` → 188/188.

| Набір | Що перевіряє |
|---|---|
| Unit — домен | інваріанти без БД: раунд/оцінка поза діапазоном, StrongHire < 8, дублі навичок, остання навичка, **відхилена операція не змінює стан**, рівність Value Objects за значенням |
| Unit — валідація | ключі помилок `Scores.technical`, `Contact.Links.github`; усі помилки разом; асинхронні правила (моки репозиторіїв), які не ходять у БД для явно некоректних полів; ObjectId; відсутні колекції → 400, а не 500 |
| Unit — pipeline | справжній `AddApplication()` з моками: невалідна команда не доходить до обробника, і це видно в лозі; порядок behaviors; персональні дані не логуються; 409 до збереження при застарілому If-Match; неочікуваний виняток логується з назвою запиту |
| Unit — мапінг | AutoMapper валідний; BSON-форма документів (camelCase, без `_t`, null-полів і порожніх масивів); **кожен документ Лаб. 01 без втрат проходить через доменну модель** |
| Unit — архітектура | Domain → нічого (з MongoDB лише Bson); Application → лише Domain, без MongoDB.Driver і ASP.NET; контролери без репозиторіїв і MongoDB; 15 запитів, кожен — ICommand/IQuery з одним обробником і валідатором |
| Інтеграційні (MongoDB у Docker) | індекси й JSON Schema валідатори; ідемпотентний сідінг; **конфлікт двох одночасних оновлень**; документ Лаб. 01 без `version` оновлюється й не губить невідомі секції; unique-індекси → DuplicateKey; JSON Schema Лаб. 01 відхиляє документ (121); курсор без дублів і пропусків; `$elemMatch`; text-індекс; `$facet`; агрегації збігаються з запитами Лаб. 01; **сервіс стартує на базі, створеній справжнім скриптом Лаб. 01** |
| API (`WebApplicationFactory`) | 201 + Location з ObjectId; 400 з помилками по полях; 400/409 на дублікати; ETag → If-Match → 409; 400 правило домену; 404 vs 400; 204; пагінація; enum рядками; Swagger + `/health`; **MongoDB недоступна → 503 + Retry-After** |

---

## 12. Що здається

| Вимога | Де |
|---|---|
| Git-репозиторій з чотирма проєктами; README зі схемою шарів та інструкцією запуску | https://github.com/NatalieShostak6/Recruitment2, гілка `lab-04`; §1, §2 |
| Swagger | [docs/lab04/swagger.json](lab04/swagger.json) — документ OpenAPI, який віддає `/swagger/v1/swagger.json`: 15 операцій у групах `Resumes` / `InterviewNotes` (перелік — §8.1); інтерактивно — `https://localhost:7174/swagger` після запуску |
| Документ у MongoDB | [docs/lab04/mongodb-documents.txt](lab04/mongodb-documents.txt) — справжній вивід `mongosh`: документи `interviewNotes` і `resumes` у структурі Лаб. 01, без внутрішніх полів .NET |
| Результат `getIndexes()` | [docs/lab04/mongodb-indexes.txt](lab04/mongodb-indexes.txt) — справжній вивід `db.resumes.getIndexes()` і `db.interviewNotes.getIndexes()` для бази, яку сервіс створив сам |
| Демонстрація: помилка валідації до обробника (за логами) | `bash scripts/demo-lab04.sh` і консоль API; приклад логу — [docs/lab04/validation-before-handler.log.txt](lab04/validation-before-handler.log.txt) |
| Демонстрація: конфлікт версій або дублікат (409) | той самий скрипт: PUT з застарілим If-Match → 409 `version_conflict`; перенесення нотатки на зайнятий раунд → 409 `duplicate_key` ([вивід](lab04/demo-output.txt)) |

---

## 13. Робота з Git

* `main` — стабільна гілка; Лаб. 02 і Лаб. 03 уже злиті в неї (PR #1 і #2).
* `lab-04` відгалужена від **актуального `main`** (після злиття Лаб. 03), тож діапазон `main..lab-04` містить лише коміти Лаб. 04. Система перевірки бере саме його. Pull Request `lab-04 → main` відкривається **після** здачі.
* Кожна частина роботи — окрема feature-гілка, злита в `lab-04` через `merge --no-ff`, тож в історії видно етапи:
  `feature/clean-arch-setup` (Ч. 1) → `feature/talent-domain` (Ч. 2) → `feature/cqrs-application` (Ч. 3–4) → `feature/mongo-infrastructure` (Ч. 5, 8) → `feature/talent-webapi` (Ч. 6–7, Aspire) → `feature/talent-tests` (тести + виправлення знайдених ними помилок) → `feature/lab04-docs`.

---

## 14. Відповідність критеріям приймання

| Критерій | Де / як перевірити |
|---|---|
| Clean Architecture з 4 шарами й коректними залежностями; Domain не посилається на жоден шар | §2, §3; [ArchitectureTests.cs](../tests/TalentProfiles.Tests/Unit/ArchitectureTests.cs) |
| Доменні сутності з Value Objects і правильною інкапсуляцією для MongoDB | §4; [DomainTests.cs](../tests/TalentProfiles.Tests/Unit/DomainTests.cs) |
| CQRS через MediatR: окремі обробники; жоден контролер чи обробник не звертається до IMongoCollection | §5; тести `Every_request_is_a_command_or_a_query_with_exactly_one_handler`, `Controllers_talk_only_to_MediatR_never_to_MongoDB_or_repositories`, `Application_depends_only_on_Domain` |
| Pipeline Behaviors для валідації та cross-cutting concerns | §6; [PipelineTests.cs](../tests/TalentProfiles.Tests/Unit/PipelineTests.cs) |
| Правильна BSON-серіалізація (BsonClassMap) та індексація | §7; [MappingTests.cs](../tests/TalentProfiles.Tests/Unit/MappingTests.cs), `Startup_creates_lab01_indexes_and_json_schema_validators` |
| API-контролери з AutoMapper і правильними HTTP-кодами | §8; [ApiTests.cs](../tests/TalentProfiles.Tests/Api/ApiTests.cs) |
| Централізована обробка помилок з підтримкою MongoDB-винятків | §9; тести `Moving_a_note_to_a_taken_round_returns_409_from_the_unique_index`, `Database_outage_returns_503_problem_details` |
| FluentValidation у pipeline MediatR, включно з MongoDB-специфічними правилами | §6; [ValidationTests.cs](../tests/TalentProfiles.Tests/Unit/ValidationTests.cs) (ObjectId, асинхронні правила) |
| Swagger-документація | `/swagger`; XML-коментарі контролерів і команд; тест `Swagger_describes_all_endpoints_and_health_includes_mongodb` |
| Сідінг і автоматичне створення індексів | §10; [MongoIntegrationTests.cs](../tests/TalentProfiles.Tests/Integration/MongoIntegrationTests.cs), [Lab01CompatibilityTests.cs](../tests/TalentProfiles.Tests/Integration/Lab01CompatibilityTests.cs) |

**Самоперевірка з методички:**

* `TalentProfiles.Domain` не має посилань на інші проєкти ✔
* жоден контролер чи обробник не звертається до IMongoCollection ✔
* команда з оцінкою поза діапазоном повертає 400 ще до обробника, і в лозі LoggingBehavior обробник не з'являється ✔
* `db.interviewNotes.find()` показує документи без внутрішніх полів .NET; `getIndexes()` показує створені індекси ✔
* повторний запис того самого раунду / повторне резюме того самого кандидата відхиляються; повторний запуск не дублює seed-дані ✔

---

## 15. Відповіді на контрольні питання

**Сформулюйте правило залежностей Clean Architecture. Чим вона відрізняється від тришарової архітектури Лаб. 02–03?** Залежності в коді спрямовані лише всередину: зовнішній шар може знати про внутрішній, але не навпаки. У тришаровій архітектурі BLL залежить від DAL (Лаб. 03: `VacancyCatalog.Bll → VacancyCatalog.Dal → EF Core`), тож бізнес-логіка тягне за собою технологію зберігання. У Clean Architecture залежність інвертована. Інтерфейс репозиторію оголошено в Domain, а Infrastructure його реалізує й посилається на Domain. У центрі домен, що не знає ні про БД, ні про HTTP.

**Чому Domain не повинен мати зовнішніх залежностей, навіть від MongoDB.Driver?** Бізнес-правила (раунд 1–10, StrongHire ≥ 8, одна навичка мінімум) не мають змінюватися через зміну БД, драйвера чи фреймворку. Чистий домен тестується без бази (тести домену працюють за мілісекунди) і не може випадково виконати запит. Його можна перенести на інше сховище без переписування правил. Єдиний компроміс — тип `ObjectId` з `MongoDB.Bson`, і це лише тип ідентифікатора без доступу до даних.

**Чому обробник запиту звертається до IReviewQueries (тут IResumeQueries), а не до IMongoCollection?** Інакше Application залежав би від Infrastructure, і правило залежностей порушилося б. Через інтерфейс обробник лишається тестованим (тут — з моками), а Infrastructure вільна оптимізувати читання: проєкції, `$facet`, `$elemMatch`, text-індекс. Сторона читання не мусить завантажувати агрегат і може повертати DTO одразу з бази. Так само в eShop влаштовано `IOrderQueries`.

**Чим Command відрізняється від Query? Чому різні обробники?** Команда змінює стан, проходить через доменну модель (інваріанти) і репозиторій, з контролем версій. Запит лише читає й повертає DTO в потрібній клієнтові формі, без доменних правил. Окремі обробники означають окремі моделі: запис оптимізований під цілісність, читання — під швидкість і форму відповіді. Кожен обробник малий, з однією відповідальністю, і їх можна масштабувати й кешувати незалежно.

**Що таке Value Object? Чому він незмінний і порівнюється за значенням?** Це об'єкт без власної ідентичності, визначений лише своїми значеннями: `Interviewer`, `InterviewScores`, `Email`. Два `Interviewer` з тими самими userId/displayName/role — одне й те саме. Незмінність означає, що інваріанти перевіряються один раз у конструкторі й більше не можуть порушитися. Об'єкт безпечно передавати й використовувати спільно, бо ніхто не змінить його «за спиною». Для зміни створюється новий об'єкт.

**Чому BSON-мапінг налаштовується в Infrastructure через BsonClassMap, а не атрибутами?** Атрибути (`[BsonElement]`, `[BsonId]`) прив'язали б доменні класи до MongoDB.Bson і до деталей зберігання, і Domain почав би знати, як він лежить у базі. `BsonClassMap` описує те саме зовні: імена полів, приватні колекції, створення VO через конструктор, extra elements. Домен лишається чистим, а зміна формату зберігання не зачіпає бізнес-код.

**Що таке Pipeline Behavior і чим він схожий на middleware? Чи важливий порядок?** Це обгортка навколо виклику обробника, через яку проходить кожна команда й кожен запит. Як і middleware в ASP.NET Core, кожен behavior отримує `next` і вирішує, що робити до і після. Відрізняється рівень: MediatR замість HTTP. Порядок важливий: Logging стоїть зовні, тому бачить і відмову валідації. Validation стоїть перед Performance, тож некоректний запит не доходить до обробника й не потрапляє в метрики БД. Performance найближчий до обробника, тому міряє саме роботу з MongoDB.

**Як версія документа й ETag/If-Match захищають від втрати одночасних змін?** GET повертає версію в ETag. Клієнт надсилає її в If-Match разом зі зміною, і сервер застосовує зміну лише до документа з цією версією: `ReplaceOne({ _id, version: N }, … version: N+1)`. Якщо інший клієнт устиг змінити документ, версія вже N+1, фільтр нічого не знаходить, і повертається 409 замість мовчазного перезапису чужої зміни (lost update). Клієнт перечитує документ і вирішує, що робити.

**Чим курсорна пагінація відрізняється від skip/limit і коли вона ефективніша?** `skip(N)` змушує базу пройти й відкинути N документів, тож сторінка 1000 повільніша за першу. Якщо між запитами додали документ, елементи зсуваються, і з'являються дублі або пропуски. Курсор (`_id < останній отриманий`) іде по індексу одразу до потрібного місця, тож вартість однакова для будь-якої сторінки і зсувів немає. Курсорна пагінація краща для великих наборів і нескінченних стрічок. Skip/limit зручніший, коли потрібні номери сторінок і `totalCount` (тут — список нотаток).

**Навіщо ProductName (тут vacancyTitle, candidateFullName) денормалізовано, якщо є посилання на Каталог?** MongoDB не має JOIN між базами, а Каталог — окремий мікросервіс з окремою базою. Копія назви дозволяє показати список нотаток і порахувати статистику по вакансіях одним запитом до власної бази, без мережевого виклику й без залежності від доступності Каталогу. Ціна — копія може застаріти. Для назви вакансії в історичній нотатці це навіть правильно: нотатка фіксує, як вакансія називалася на момент співбесіди.
