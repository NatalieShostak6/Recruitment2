# Recruitment — Hiring API (Практичне заняття №2)

**Тема:** ASP.NET. Тришарова архітектура на базі ADO.NET та Dapper.
**Що це:** мікросервіс контексту **Hiring** (база `HiringDb` з Лаб. 01) як самостійна вертикаль — від бази до API:
DAL на ADO.NET і Dapper → BLL з транзакціями через Unit of Work → Web API з коректними HTTP-статусами.
Сервіс і SQL Server запускаються однією командою через .NET Aspire.

> Документація Лаб. 01 (проєктування трьох баз, ERD, політика дублювання) — у [docs/lab01-databases.md](lab01-databases.md).

---

## Зміст

1. [Швидкий старт](#1-швидкий-старт)
2. [Схема рішення](#2-схема-рішення)
3. [Data Access Layer](#3-data-access-layer)
4. [Business Logic Layer](#4-business-logic-layer)
5. [Web API](#5-web-api)
6. [Транзакційна операція «Найняти»](#6-транзакційна-операція-найняти)
7. [Приклади запитів (curl)](#7-приклади-запитів-curl)
8. [Тести](#8-тести)
9. [Робота з Git](#9-робота-з-git)
10. [Відповідність критеріям приймання](#10-відповідність-критеріям-приймання)
11. [Відповіді на контрольні питання](#11-відповіді-на-контрольні-питання)

---

## 1. Швидкий старт

### 1.1. Вимоги

| Що | Версія | Перевірка |
|---|---|---|
| .NET SDK | 10.0 (LTS) | `dotnet --list-sdks` |
| Docker Desktop | будь-яка актуальна, запущений | `docker info` |
| Довірений dev-сертифікат HTTPS | — | `dotnet dev-certs https --trust` (один раз; Windows покаже діалог підтвердження) |

Окремо встановлювати Aspire не потрібно: AppHost — звичайний .NET-проєкт із NuGet-пакетами `Aspire.Hosting.*` 17.0.

### 1.2. Запуск однією командою (Aspire)

```bash
git clone https://github.com/NatalieShostak6/Recruitment2.git
cd Recruitment2
git checkout lab-02
dotnet run --project src/Recruitment.AppHost
```

Що відбувається:

1. Aspire піднімає контейнер **SQL Server** (`sql`) і створює базу **`HiringDb`**.
2. Запускається **`recruitment-api`** — але лише після того, як база готова (`WaitFor`).
3. API отримує рядок підключення як `ConnectionStrings__HiringDb` (ім'я ресурсу = ім'я рядка підключення, тому код API не змінюється) і змінну `Database__ApplyScripts=true` — порожню базу наповнюють скрипти Лаб. 01: `schema.sql` → `procedures.sql` → `seed.sql`.
4. У консолі з'являється посилання на **Aspire Dashboard** (`https://localhost:17121/login?t=...`).

У Dashboard обидва ресурси мають бути в стані **Running**. Посилання **Swagger UI** у рядку `recruitment-api` відкриває документацію API (`https://localhost:7067/swagger`).

**Знімки екрана.** Aspire Dashboard — ресурси `recruitment-api`, `sql`, `HiringDb` у стані Running:

![Aspire Dashboard](aspire%20dashboard.jpg)

Swagger UI (`/swagger`):

![Swagger — Applications](swagger1.jpg)
![Swagger — Candidates, Vacancies](swagger2.jpg)

Перший запуск довший: Docker завантажує образ `mcr.microsoft.com/mssql/server` (~1.5 ГБ). Дані контейнера живуть до зупинки AppHost — кожен запуск починається з чистого seed, що зручно для демонстрації.

### 1.3. Запуск без Aspire (наявна база з Лаб. 01)

```bash
docker compose up -d                      # SQL Server з Лаб. 01 (localhost,1433)
# виконати project1-hiring/schema.sql, procedures.sql, seed.sql — див. docs/lab01-databases.md §6
dotnet run --project src/Recruitment.Api --launch-profile https
```

Рядок підключення `HiringDb` винесено в [appsettings.json](../src/Recruitment.Api/appsettings.json) (логін `hiring_app` з мінімальними правами з Лаб. 01). Його перевизначає змінна оточення:

```bash
# bash
export ConnectionStrings__HiringDb="Server=localhost,1433;Database=HiringDb;User Id=hiring_app;Password=...;TrustServerCertificate=True"
# PowerShell
$env:ConnectionStrings__HiringDb = "Server=localhost,1433;Database=HiringDb;User Id=hiring_app;Password=...;TrustServerCertificate=True"
```

Саме цей механізм використовує Aspire.

### 1.4. Ліцензійний ключ AutoMapper (необов'язково)

AutoMapper 15+ потребує безкоштовного Community-ключа ([automapper.io](https://automapper.io)). Без ключа мапінг працює, але в лог пишеться повідомлення про відсутню ліцензію. Ключ не комітиться — він читається з конфігурації `AutoMapper:LicenseKey`:

```bash
dotnet user-secrets set "AutoMapper:LicenseKey" "<ключ>" --project src/Recruitment.Api
```

---

## 2. Схема рішення

```mermaid
flowchart LR
    C["Клієнт<br/>Swagger / curl"] -->|HTTP + JSON| API
    subgraph API["Recruitment.Api"]
        CT["Controllers"]
        EH["DomainExceptionHandler<br/>→ ProblemDetails"]
    end
    subgraph BLL["Recruitment.Bll"]
        S["Services"]
        D["DTO + DataAnnotations"]
        M["AutoMapper profiles"]
    end
    subgraph DAL["Recruitment.Dal"]
        U["UnitOfWork + DbSession"]
        R1["VacancyRepository<br/>ADO.NET"]
        R2["Candidate / Application / Offer<br/>Dapper"]
    end
    DOM["Recruitment.Domain<br/>моделі, винятки"]
    DB[("SQL Server<br/>HiringDb")]

    CT -->|DTO| S
    S -->|моделі| U
    U --> R1 & R2
    R1 & R2 -->|SQL, параметри| DB
    BLL -.-> DOM
    DAL -.-> DOM
    API -.-> DOM
```

Залежності йдуть в один бік: **Api → Bll → Dal**, спільні моделі й винятки — у **Domain**. API не посилається на DAL: архітектурний тест перевіряє, що в збірці `Recruitment.Api` немає посилань на `Recruitment.Dal`, `Microsoft.Data.SqlClient` і `Dapper`.

| Проєкт | Призначення |
|---|---|
| [Recruitment.Api](../src/Recruitment.Api) | контролери, глобальний обробник винятків, middleware кореляції, Swagger, налаштування хосту |
| [Recruitment.Bll](../src/Recruitment.Bll) | сервіси, DTO, профілі AutoMapper, реєстрація в DI |
| [Recruitment.Dal](../src/Recruitment.Dal) | `IGenericRepository<T>`, репозиторії ADO.NET і Dapper, `UnitOfWork`, трансляція `SqlException`, ініціалізація бази |
| [Recruitment.Domain](../src/Recruitment.Domain) | моделі за таблицями Лаб. 01, константи статусів, доменні винятки |
| [Recruitment.AppHost](../src/Recruitment.AppHost) | .NET Aspire: SQL Server + база + API однією командою |
| [Recruitment.ServiceDefaults](../src/Recruitment.ServiceDefaults) | OpenTelemetry, health checks (`/health`, `/alive`) для Aspire Dashboard |
| [Recruitment.Tests](../tests/Recruitment.Tests) | unit-, API- та інтеграційні тести |

Предметна область замість «Замовлень» з методички:

| Методичка | Цей проєкт |
|---|---|
| Customers | `Candidates` (+ `CandidateProfiles`, 1:1) |
| Products | `Vacancies` — локальна копія довідника вакансій |
| Orders | `Applications` — заявки (+ `ApplicationStageHistory`, `Offers`) |
| OrderItem.ProductName/UnitPrice — знімок | `Applications.VacancyTitle/CompanyName` — знімок на момент подання |
| `usp_ConfirmOrder` | `usp_Application_ChangeStatus`, `usp_Offer_Create`, `usp_Application_Search` |
| «Підтвердити замовлення» | **«Найняти кандидата»** (`POST /api/applications/{id}/hire`) |

---

## 3. Data Access Layer

### 3.1. Репозиторії

| Репозиторій | Технологія | Специфічні запити |
|---|---|---|
| [`IGenericRepository<T>`](../src/Recruitment.Dal/Repositories/Interfaces/IGenericRepository.cs) | — | спільний CRUD: `GetByIdAsync`, `GetAllAsync`, `AddAsync`, `DeleteAsync` |
| [`BaseDapperRepository<T>`](../src/Recruitment.Dal/Repositories/Dapper/BaseDapperRepository.cs) | Dapper | реалізація спільного CRUD + обгортки `QueryAsync/ExecuteAsync` з поточною транзакцією та `CancellationToken` |
| [`VacancyRepository`](../src/Recruitment.Dal/Repositories/AdoNet/VacancyRepository.cs) | **чистий ADO.NET** | `SqlCommand`, типізовані `SqlParameter`, `SqlDataReader`, ручний мапінг; `GetByIdForUpdateAsync` з `UPDLOCK`; **свідомо не успадковує** Generic Repository |
| [`CandidateRepository`](../src/Recruitment.Dal/Repositories/Dapper/CandidateRepository.cs) | Dapper | JOIN + multi-mapping «кандидат + профіль»; оптимістичне оновлення за `ROWVERSION` |
| [`ApplicationRepository`](../src/Recruitment.Dal/Repositories/Dapper/ApplicationRepository.cs) | Dapper | multi-mapping трьох типів **одним запитом** (заявка + історія + офер, `splitOn: "Id,ApplicationId"`); `usp_Application_ChangeStatus` і `usp_Application_Search` з `CommandType.StoredProcedure` |
| [`OfferRepository`](../src/Recruitment.Dal/Repositories/Dapper/OfferRepository.cs) | Dapper | `usp_Offer_Create` з `CommandType.StoredProcedure`; ключ — `ApplicationId` |

Усі методи асинхронні й повертають моделі (`Candidate`, `JobApplication`...), а не `SqlDataReader`/`DataTable`.

**Параметризація (OWASP).** Усі значення передаються лише параметрами (`@Id`, `@Email`, `DynamicParameters`, `SqlParameter`). У текст SQL підставляються тільки константи коду (імена таблиць/колонок у `BaseDapperRepository`). Перевірка — інтеграційний тест: `Sean O'Brien` і рядок `x'); DROP TABLE dbo.Candidates; --` зберігаються як звичайні дані.

### 3.2. Unit of Work

* [`DbSession`](../src/Recruitment.Dal/Infrastructure/DbSession.cs) — **одне з'єднання на scope** (HTTP-запит) і поточна транзакція. Репозиторії отримують сесію, а не рядок підключення.
* [`UnitOfWork`](../src/Recruitment.Dal/UnitOfWork.cs) відкриває транзакцію з обраним `IsolationLevel` і кладе її в сесію — тому транзакція автоматично **спільна для ADO.NET- і Dapper-репозиторіїв**.
* `ExecuteInTransactionAsync(...)` гарантує **Commit або Rollback**: Commit, якщо дія завершилась успішно, інакше Rollback і повторний `throw`. `DisposeAsync` відкочує незавершену транзакцію. Якщо SQL Server уже сам відкотив транзакцію (`XACT_ABORT ON` у процедурах), повторний Rollback не маскує первинну помилку.
* Реєстрація в DI: `DbSession`, репозиторії й `IUnitOfWork` — **Scoped** ([DependencyInjection.cs](../src/Recruitment.Dal/DependencyInjection.cs)).

### 3.3. Рівень ізоляції

Обрано **READ COMMITTED** (рівень за замовчуванням SQL Server) + точкові блокування.

| Рівень | Аномалії, яких уникає | Ціна |
|---|---|---|
| READ UNCOMMITTED | — | брудне читання; неприйнятно для грошей і статусів |
| **READ COMMITTED** ✔ | брудне читання | неповторюване читання й фантоми можливі → закриваємо точковими `UPDLOCK` |
| REPEATABLE READ | + неповторюване читання | S-блокування всіх прочитаних рядків до кінця транзакції |
| SERIALIZABLE | + фантоми | діапазонні блокування, найбільше очікувань і взаємоблокувань |

**Компроміс «менше аномалій ↔ більше блокувань».** Вищі рівні ізоляції блокують *усе прочитане*. Для операції «Найняти» це шкідливо: два паралельні найми на одну вакансію при REPEATABLE READ утримували б кожен «свою» заявку і чекали на чужу — взаємоблокування (deadlock 1205). Тому цілісність забезпечено інакше:

* **песимістично** — `UPDLOCK` на рядку вакансії першим кроком (`GetByIdForUpdateAsync`) серіалізує всі операції над вакансією; процедури Лаб. 01 так само беруть `UPDLOCK` на заявці;
* **атомарним «перевір-і-зміни»** — `UPDATE ... WHERE IsOpen = 1` і перевірка кількості змінених рядків;
* **оптимістично** — `ROWVERSION` для редагування кандидата (`PUT /api/candidates/{id}` з застарілим `rowVersion` → 409).

### 3.4. SqlException → доменні винятки

[`SqlErrorTranslator`](../src/Recruitment.Dal/Infrastructure/SqlErrorTranslator.cs) перетворює помилки SQL Server на доменні винятки, тож BLL і API нічого не знають про `SqlException`:

| Код SQL Server | Джерело | Доменний виняток | HTTP |
|---|---|---|---|
| 50001, 50014, 50011 | `THROW` у процедурах (не знайдено) | `NotFoundException` | 404 |
| 50002, 50003, 50004, 50005, 50012, 50013 | `THROW` у процедурах (бізнес-правило) | `BusinessConflictException` | 409 |
| 2601, 2627 | порушення UNIQUE / PK | `BusinessConflictException` | 409 |
| 547 | порушення FK / CHECK | `BusinessConflictException` | 409 |
| інші | мережа, таймаут... | не транслюється | 500 |

Логи пишуться з кореляційним ідентифікатором і номером помилки, без рядка підключення й значень параметрів.

### 3.5. Ініціалізація бази

[`DatabaseInitializer`](../src/Recruitment.Dal/Initialization/DatabaseInitializer.cs) (вмикається `Database:ApplyScripts=true`) виконує скрипти Лаб. 01, розбиваючи їх на пакети за рядками `GO`, як це робить `sqlcmd`. Скрипти не дублюються: `Recruitment.Dal.csproj` копіює їх у вихідну теку з `project1-hiring/`.

Щоб скрипти виконувались автоматично, у Лаб. 02 у них виправлено три речі (окремі коміти):
* `schema.sql`: `# 1. Candidates` — `#` не є коментарем у T-SQL;
* `schema.sql`: пароль логіна `hiring_app` містив ім'я логіна, і SQL Server відхиляв його (`CHECK_POLICY = ON`, помилка 33064) → новий пароль `Recruit_Svc!2024`;
* `seed.sql`: ручні перевірки, які навмисно викликають помилки процедур, винесено в `checks.sql`.

---

## 4. Business Logic Layer

* **DTO** для кожного API-контракту ([Dtos](../src/Recruitment.Bll/Dtos)): окремі для відповіді (`CandidateDto`, `ApplicationDetailsDto`...) і для запитів (`CreateCandidateDto`, `ChangeStatusDto`, `HireDto`...).
* **AutoMapper** ([MappingProfiles.cs](../src/Recruitment.Bll/Mapping/MappingProfiles.cs)): моделі → DTO; DTO запитів → моделі з `MemberList.Source` (кожне поле запиту має кудись потрапити). Тест `AssertConfigurationIsValid()` проходить.
* **Валідація на двох рівнях:**
  1. **DataAnnotations** на DTO (`[Required]`, `[StringLength]`, `[Range]`, `[AllowedValues]`, `[RegularExpression]` для email, узгоджений із `CHECK` у БД) — `[ApiController]` відхиляє запит із 400 ще до сервісу;
  2. **правила з даними з БД** — у сервісах: кандидат і вакансія існують, вакансія відкрита, немає дубля заявки, email унікальний, дата старту офера не в минулому, немає активних заявок перед видаленням.
* **Сервіси** ([Services](../src/Recruitment.Bll/Services)) працюють лише через `IUnitOfWork` і кидають `NotFoundException`, `BusinessConflictException`, `ValidationException`.
* **Знімок даних** (політика Лаб. 01): при поданні заявки назва вакансії й компанії копіюються з `Vacancies` у `Applications.VacancyTitle/CompanyName`.

Операції, що змінюють кілька таблиць в одній транзакції:

| Операція | Таблиці |
|---|---|
| Створити кандидата | `Candidates` + `CandidateProfiles` |
| Подати заявку | `Applications` + `ApplicationStageHistory` (зі знімком із `Vacancies`) |
| Створити офер (`usp_Offer_Create`) | `Offers` + `Applications` + `ApplicationStageHistory` |
| **Найняти** | `Offers` + `Applications` + `ApplicationStageHistory` + `Vacancies` |

---

## 5. Web API

Маршрути задані атрибутами, усі дії асинхронні, `CancellationToken` передається до DAL. Контролери не містять SQL, бізнес-правил і `try/catch`.

| Метод і маршрут | Опис | Успіх | Помилки |
|---|---|---|---|
| `GET /api/candidates` | усі кандидати | 200 | |
| `GET /api/candidates/{id:long}` | кандидат із профілем | 200 | 404 |
| `POST /api/candidates` | створити (кандидат + профіль) | 201 + Location | 400, 409 |
| `PUT /api/candidates/{id:long}` | оновити з `rowVersion` | 200 | 400, 404, 409 |
| `DELETE /api/candidates/{id:long}` | м'яке видалення | 204 | 404, 409 |
| `GET /api/vacancies?onlyOpen=` | вакансії (ADO.NET) | 200 | |
| `GET /api/vacancies/{id:long}` | вакансія | 200 | 404 |
| `POST /api/vacancies` | додати з Id каталогу | 201 + Location | 400, 409 |
| `PUT /api/vacancies/{id:long}` | оновити / відкрити / закрити | 200 | 400, 404 |
| `DELETE /api/vacancies/{id:long}` | м'яке видалення | 204 | 404, 409 |
| `GET /api/applications?vacancyId=&status=&search=&page=&pageSize=` | пошук (`usp_Application_Search`) | 200 | 400 |
| `GET /api/applications/{id:long}` | заявка + історія + офер | 200 | 404 |
| `POST /api/applications` | подати заявку | 201 + Location | 400, 409 |
| `PUT /api/applications/{id:long}` | оцінка рекрутера | 200 | 400, 404, 409 |
| `DELETE /api/applications/{id:long}` | м'яке видалення | 204 | 404 |
| `POST /api/applications/{id:long}/status` | перехід статусу (`usp_Application_ChangeStatus`) | 204 | 400, 404, 409 |
| `POST /api/applications/{id:long}/offer` | офер (`usp_Offer_Create`) | 201 + Location | 400, 404, 409 |
| `POST /api/applications/{id:long}/hire` | **найняти** (транзакція) | 200 | 404, 409 |

**Помилки** перетворює один глобальний обробник [`DomainExceptionHandler`](../src/Recruitment.Api/Infrastructure/DomainExceptionHandler.cs) (`IExceptionHandler` + `AddProblemDetails`). Кожна відповідь з помилкою — `application/problem+json` з `traceId` і `correlationId` (заголовок `X-Correlation-ID` повертається в кожній відповіді). Для 500 внутрішні подробиці не розкриваються.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Business rule violation.",
  "status": 409,
  "detail": "Transition \"Hired\" -> \"Hired\" is not allowed",
  "instance": "POST /api/applications/6/hire",
  "errorCode": "50002",
  "traceId": "00-aab26261c0a37d8b0472c8ff07ea16b7-dee34f6a71e26379-01",
  "correlationId": "aab26261c0a37d8b0472c8ff07ea16b7"
}
```

**Swagger** (Swashbuckle) — `/swagger`, з XML-коментарями з API і BLL та описом усіх кодів відповіді.

---

## 6. Транзакційна операція «Найняти»

`POST /api/applications/{id}/hire` ([ApplicationService.HireAsync](../src/Recruitment.Bll/Services/ApplicationService.cs)) — **або всі зміни, або жодної**:

```mermaid
sequenceDiagram
    participant S as ApplicationService
    participant U as UnitOfWork
    participant A as ApplicationRepository (Dapper)
    participant V as VacancyRepository (ADO.NET)
    participant O as OfferRepository (Dapper)
    participant DB as SQL Server
    S->>U: BeginTransaction(ReadCommitted)
    S->>A: GetById(id)
    S->>V: GetByIdForUpdate(vacancyId)
    V->>DB: SELECT ... WITH (UPDLOCK)
    S->>O: GetById(id) — офер Sent?
    S->>O: UpdateStatus(Accepted)
    O->>DB: UPDATE Offers
    S->>A: ChangeStatus(Hired)
    A->>DB: EXEC usp_Application_ChangeStatus (UPDATE Applications + INSERT History)
    S->>V: Close(vacancyId)
    V->>DB: UPDATE Vacancies ... WHERE IsOpen = 1
    S->>A: інші активні заявки → Rejected
    alt усе успішно
        S->>U: Commit
    else будь-який крок упав
        S->>U: Rollback — без часткових змін
    end
```

| Ситуація | Результат |
|---|---|
| офер `Sent`, вакансія відкрита | **200**: офер `Accepted`, заявка `Hired`, вакансію закрито, інші активні заявки → `Rejected` |
| вакансію вже закрито | **409**, офер і заявка **відкочені** (крок 3 упав після кроків 1–2) |
| заявка вже `Hired` (повторний найм) | **409** (`50002`, перехід `Hired → Hired` недопустимий) |
| офера немає / він `Declined` | **409** |
| неіснуючий Id | **404** |

---

## 7. Приклади запитів (curl)

Запуск — у Git Bash (або в будь-якому shell з `curl`). Ті самі запити є у файлі [Recruitment.Api.http](../src/Recruitment.Api/Recruitment.Api.http) (VS Code REST Client / Visual Studio), а повний демонстраційний сценарій — у [scripts/demo.sh](../scripts/demo.sh).

```bash
API=https://localhost:7067

# 200 — заявка з історією й офером
curl -s $API/api/applications/1

# 404 — неіснуючий Id (ProblemDetails, а не 500)
curl -s -i $API/api/applications/999999

# 201 + Location — спецсимвол у даних не ламає SQL
curl -s -i -X POST $API/api/candidates -H "Content-Type: application/json" \
  -d '{"email":"sean.obrien@example.com","fullName":"Sean O'"'"'Brien","source":"LinkedIn"}'

# 400 — валідація DTO
curl -s -X POST $API/api/candidates -H "Content-Type: application/json" \
  -d '{"email":"bad","fullName":"X","source":"Fax"}'

# 409 — недопустимий перехід (заявка 4 у стані Applied)
curl -s -X POST $API/api/applications/4/status -H "Content-Type: application/json" -d '{"status":"Interview"}'

# --- Транзакція та її ВІДКАТ ---
# 1) закрити вакансію 6
curl -s -X PUT $API/api/vacancies/6 -H "Content-Type: application/json" \
  -d '{"title":"Frontend Developer (React)","companyName":"GreenCity Tech","departmentName":"Web","isOpen":false}'
# 2) найняти за заявкою 6 -> 409, усе відкочено
curl -s -X POST $API/api/applications/6/hire -H "Content-Type: application/json" -d '{}'
# 3) заявка 6 досі Offer, офер досі Sent
curl -s $API/api/applications/6

# --- Успішна транзакція ---
curl -s -X PUT $API/api/vacancies/6 -H "Content-Type: application/json" \
  -d '{"title":"Frontend Developer (React)","companyName":"GreenCity Tech","departmentName":"Web","isOpen":true}'
curl -s -X POST $API/api/applications/6/hire -H "Content-Type: application/json" -d '{"actor":"hr.director"}'   # 200
curl -s -X POST $API/api/applications/6/hire -H "Content-Type: application/json" -d '{}'                         # 409
```

---

## 8. Тести

```bash
dotnet test                                     # усі тести (інтеграційним потрібен Docker)
dotnet test --filter "Category!=Integration"    # лише unit- і API-тести
```

| Група | Що перевіряє |
|---|---|
| Unit ([Unit](../tests/Recruitment.Tests/Unit)) | сервіси BLL з моками репозиторіїв (Moq) і фейковим UoW: найм фіксує одну транзакцію, при закритій вакансії — Rollback; знімок назви вакансії; валідації; `AssertConfigurationIsValid()`; розбиття скриптів за `GO`; архітектурні залежності |
| API ([Api](../tests/Recruitment.Tests/Api)) | `WebApplicationFactory`: 201 + Location, 204, 400, 404, 409, 500 без внутрішніх деталей, `traceId` у ProblemDetails, `swagger.json` |
| Інтеграційні ([Integration](../tests/Recruitment.Tests/Integration)) | справжній SQL Server (Testcontainers) + скрипти Лаб. 01: `O'Brien`; **помилка в другому репозиторії відкочує зміни першого**; атомарний найм із відкатом; повторний найм → 50002; UNIQUE 2601 → конфлікт |

---

## 9. Робота з Git

* `main` — стабільна гілка (Лаб. 01).
* `lab-02` — гілка лабораторної (роль `develop`): у неї вливаються feature-гілки через `merge --no-ff`, тому в історії видно кожну частину роботи:
  `feature/solution-setup` → `feature/dal` → `feature/bll` → `feature/api` → `feature/aspire` → `feature/tests` → `feature/docs`.
* Pull Request `lab-02 → main` з описом відкривається після здачі.

---

## 10. Відповідність критеріям приймання

| Критерій | Де / як перевірити |
|---|---|
| Generic Repository, 1 репозиторій на ADO.NET, 2+ на Dapper | §3.1: `IGenericRepository<T>`, `VacancyRepository` (ADO.NET), `CandidateRepository`, `ApplicationRepository`, `OfferRepository` (Dapper) |
| Unit of Work з транзакціями | `UnitOfWork.ExecuteInTransactionAsync`, рівень ізоляції — §3.3 |
| Усі запити параметризовані; O'Brien не ламає SQL | §3.1; тест `Special_characters_are_passed_as_parameters_and_do_not_break_sql` |
| Помилка в другому репозиторії відкочує зміни першого | тест `Error_in_second_repository_rolls_back_changes_of_the_first`; через API — §7 «Транзакція та її відкат» |
| DTO, профілі AutoMapper, сервіси через UoW, доменні винятки | §4; тест `AutoMapper_configuration_is_valid` |
| Контролери без SQL і бізнес-правил | [Controllers](../src/Recruitment.Api/Controllers); тест `Api_does_not_depend_on_Dal_directly` |
| Атрибутна маршрутизація, асинхронність, коректні статуси, ProblemDetails | §5 |
| Повторне підтвердження → 409, неіснуючий Id → 404 | `POST /api/applications/6/hire` двічі; `GET /api/applications/999999` |
| API і база запускаються однією командою | `dotnet run --project src/Recruitment.AppHost`; у Dashboard `sql`, `HiringDb`, `recruitment-api` — Running |
| README і Swagger | цей файл; `/swagger` |

---

## 11. Відповіді на контрольні питання

**У якому напрямку спрямовані залежності тришарової архітектури?** Згори вниз: Api → Bll → Dal; спільні моделі й винятки — у Domain. Нижній шар нічого не знає про верхній, тому DAL можна замінити (наприклад, на EF Core) без змін API.

**Навіщо Generic Repository і чому ADO.NET-репозиторій його не успадковує?** Щоб не дублювати однаковий CRUD у кожному Dapper-репозиторії. `VacancyRepository` не успадковує його свідомо: Id вакансії приходить ззовні (немає IDENTITY), а мета — показати «ручний» ADO.NET без абстракцій.

**Чим відрізняється той самий запит через ADO.NET і через Dapper?** В ADO.NET ми самі створюємо `SqlCommand`, додаємо типізовані параметри, читаємо `SqlDataReader` і мапимо кожну колонку. Dapper робить параметри з анонімного об'єкта й мапить рядки на моделі за іменами колонок (у т.ч. multi-mapping), але SQL так само пишемо самі.

**Чому конкатенація в SQL небезпечна навіть для «просто Id»?** Значення приходить з HTTP-запиту як рядок: `1; DROP TABLE ...` або `1 OR 1=1` змінює структуру команди. Крім того, конкатенація ламає повторне використання плану виконання. Параметр завжди передається як дані.

**Як Unit of Work гарантує спільну транзакцію для кількох репозиторіїв?** Усі репозиторії одного scope отримують одну `DbSession` (одне з'єднання). UoW відкриває транзакцію й кладе її в сесію, а кожен репозиторій виконує команди з `session.Transaction`. Commit/Rollback робить лише UoW.

**Як помилка процедури стає HTTP-статусом 409?** `THROW 50002` у процедурі → `SqlException` з `Number = 50002` → `SqlErrorTranslator` у DAL → `BusinessConflictException` → `DomainExceptionHandler` в API → `409` у форматі ProblemDetails.

**Навіщо обидва рівні валідації — на DTO і в сервісі?** DataAnnotations дешево відкидають некоректні запити ще до звернення до БД. Але правила, що залежать від даних (чи існує вакансія, чи вона відкрита, чи немає дубля), можна перевірити лише в сервісі з доступом до БД.

**Чому 500 у відповідь на «не знайдено» — помилка проєктування API?** 500 означає збій сервера, а не помилку клієнта. Клієнт не може зрозуміти, що треба виправити, моніторинг фіксує хибні аварії, а retry-логіка повторює запит, який ніколи не вдасться. Правильна відповідь — 404.
