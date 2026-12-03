# Recruitment — gRPC-виклики та кешування в мікросервісній платформі (Практичне заняття №6)

**Тема:** gRPC-виклики та кешування у мікросервісній архітектурі.

**Що це:** платформа з Лаб. 05 (три мікросервіси, Gateway на YARP, Aggregator, .NET Aspire). У цій роботі додано:

* **дворівневий кеш** у спільних ServiceDefaults: L1 — `IMemoryCache` з `SizeLimit`, L2 — Redis через Aspire, інвалідація L1 між екземплярами через Redis pub/sub. Кеш підключено в **Vacancy Catalog** (довідникові дані, Лаб. 03) і **Talent Profiles** (Лаб. 04), а **Aggregator** кешує в Redis зібрані відповіді;
* **gRPC-контракти** (`.proto`) і **gRPC-сервіси** в усіх трьох мікросервісах — поруч із REST, на тих самих портах (HTTP/2 через ALPN);
* **Aggregator на gRPC:** згенеровані клієнти з `AddGrpcClient` і service discovery, паралельні виклики `Task.WhenAll`, часткові відповіді, deadline і retry на рівні каналу;
* **обсервабіліті:** gRPC-spans клієнта й сервера в одному trace, interceptor-логування, метрики `cache.hits` / `cache.misses` / `rpc.*.duration`, CorrelationId у метаданих gRPC.

Усе запускається однією командою через AppHost. Redis — ще один контейнер поруч із SQL Server і MongoDB.

> Попередні роботи в тому самому рішенні:
> Лаб. 01 — [docs/lab01-databases.md](docs/lab01-databases.md);
> Лаб. 02 (Hiring API, ADO.NET + Dapper) — [docs/lab02-hiring-api.md](docs/lab02-hiring-api.md);
> Лаб. 03 (Vacancy Catalog API, EF Core) — [docs/lab03-vacancy-catalog.md](docs/lab03-vacancy-catalog.md);
> Лаб. 04 (Talent Profiles API, Clean Architecture + CQRS + MongoDB) — [docs/lab04-talent-profiles.md](docs/lab04-talent-profiles.md);
> Лаб. 05 (платформа на .NET Aspire: ServiceDefaults, Gateway, Aggregator) — [docs/lab05-aspire-platform.md](docs/lab05-aspire-platform.md).

---

## Зміст

1. [Швидкий старт](#1-швидкий-старт)
2. [Що змінилося в платформі](#2-що-змінилося-в-платформі)
3. [Частина 1. Інфраструктура й залежності](#3-частина-1-інфраструктура-й-залежності)
4. [Частина 2. Локальне кешування (L1)](#4-частина-2-локальне-кешування-l1)
5. [Частина 3. Redis і дворівневий кеш](#5-частина-3-redis-і-дворівневий-кеш)
6. [Частина 4. gRPC-контракти й сервіси](#6-частина-4-grpc-контракти-й-сервіси)
7. [Частина 5. Aggregator на gRPC](#7-частина-5-aggregator-на-grpc)
8. [Частина 6. Обсервабіліті](#8-частина-6-обсервабіліті)
9. [Порівняння HTTP і gRPC](#9-порівняння-http-і-grpc)
10. [Самоперевірка](#10-самоперевірка)
11. [Автоматичні тести](#11-автоматичні-тести)
12. [Що здається і робота з Git](#12-що-здається-і-робота-з-git)
13. [Відповідність критеріям приймання](#13-відповідність-критеріям-приймання)
14. [Відповіді на контрольні питання](#14-відповіді-на-контрольні-питання)
15. [Примітки й обмеження](#15-примітки-й-обмеження)

---

## 1. Швидкий старт

### 1.1. Вимоги

Ті самі, що в Лаб. 05 ([docs/lab05-aspire-platform.md §1](docs/lab05-aspire-platform.md#1-швидкий-старт)): .NET 10 SDK, **запущений** Docker Desktop, довірений dev-сертифікат (`dotnet dev-certs https --trust`), паролі SQL Server і MongoDB у user secrets AppHost. Для Redis нічого налаштовувати не треба: пароль Aspire генерує сам.

### 1.2. Запуск

```bash
dotnet run --project src/Recruitment.AppHost
```

AppHost піднімає контейнери SQL Server, MongoDB і **Redis** (з томами даних), три мікросервіси, Aggregator і Gateway (`http://localhost:5000`). Адресу Dashboard друкує консоль. Сервіси стартують після Redis (`WaitFor`), тож у Dashboard ресурс `redis` — Running, а health check `cache` кожного сервісу — Healthy.

### 1.3. Демонстрація ([scripts/demo-lab06.sh](scripts/demo-lab06.sh), Git Bash)

| Команда | Що показує | Результат прогону |
|---|---|---|
| `bash scripts/demo-lab06.sh` | кеш каталогу (MISS → HIT-L1), інвалідація після PUT, Aggregator через gRPC, кеш агрегатів (MISS → HIT-L2 → BYPASS → STALE), gRPC NOT_FOUND → 404, health | [docs/lab06/demo-output.txt](docs/lab06/demo-output.txt) |
| `bash scripts/demo-lab06.sh l2` | запис у L1 прострочено (30 с), у Redis він ще є → HIT-L2 | [docs/lab06/l2-output.txt](docs/lab06/l2-output.txt) |
| `bash scripts/demo-lab06.sh redis` | `docker stop` Redis → сервіси відповідають далі, health = Degraded; `docker start` → відкладені інвалідації виконано, Healthy | [docs/lab06/redis-down-output.txt](docs/lab06/redis-down-output.txt) |
| `bash scripts/demo-lab06.sh bench 100` | HTTP проти gRPC: 100 послідовних запитів картки кожним транспортом | [docs/lab06/bench-http-vs-grpc.txt](docs/lab06/bench-http-vs-grpc.txt) |
| `bash scripts/demo-lab06.sh load 300 20` | те саме під навантаженням: 20 паралельних клієнтів | [docs/lab06/load-http-vs-grpc.txt](docs/lab06/load-http-vs-grpc.txt) |

Кожен запит скрипта має власний `X-Correlation-Id`. За ним відповідні записи знаходяться в Dashboard (Structured logs, Traces) і у файлових логах `src/<сервіс>/logs/*.json` — з них зібрано [логи-докази](#10-самоперевірка).

### 1.4. Тести

```bash
dotnet test Recruitment.sln     # 300 тестів; Docker потрібен для Testcontainers (SQL Server, MongoDB, Redis)
```

---

## 2. Що змінилося в платформі

```
                         REST (HTTP/1.1 або HTTP/2)
  клієнт ──► Gateway :5000 ──────────────────────────────► recruitment-api      (Hiring, SQL Server)
                 │                                          vacancy-catalog-api (Catalog, SQL Server) ◄─┐
                 │                                          talent-profiles-api (Talent, MongoDB)       │
                 ▼                                                    ▲  ▲  ▲                           │
             aggregator ── gRPC (HTTP/2, по одному каналу на сервіс) ─┘  │  │                           │
                 │                                                       │  │                           │
                 └──────────────► Redis ◄─────────────────────────────────┴──┴── L2 кешу + канал pub/sub ┘
                                 (L2: catalog:*, talent:*, aggregator:*;  recruitment:cache:invalidations)
```

| Сервіс | Що кешує (L1 / L2) | Інвалідація | gRPC-методи |
|---|---|---|---|
| **vacancy-catalog-api** | картка вакансії (5 хв + sliding 1 хв / 30 хв), сторінки списку вакансій (30 с / 2 хв), довідник навичок (10 хв / 1 год, пріоритет High), прогрівання на старті | синхронно після запису: ключ картки, версія сімейства списків; pub/sub | `GetVacancy`, `GetVacanciesByIds`, `ListSkills` |
| **talent-profiles-api** | статистика співбесід за вакансіями (30 с / 5 хв), нотатки співбесід заявки — на рівні gRPC (30 с / 5 хв) | MediatR pipeline behavior після команд нотаток | `ListApplicationInterviews`, `GetResume`, `GetInterviewStats` |
| **recruitment-api** | — (свідомо: статуси заявок змінюються постійно, кандидати — персональні дані) | **публікує** події змін заявок для Aggregator | `GetApplication`, `GetCandidate`, `ListVacancyApplications` |
| **aggregator** | картка заявки й воронка вакансії — лише Redis, 30 с; часткові відповіді не кешуються | слухає pub/sub усіх трьох сервісів | — (gRPC-клієнт) |

---

## 3. Частина 1. Інфраструктура й залежності

### 3.1. Пакети

| Проєкт | Пакети | Навіщо |
|---|---|---|
| [Recruitment.ServiceDefaults](src/Recruitment.ServiceDefaults/Recruitment.ServiceDefaults.csproj) | `Aspire.StackExchange.Redis.DistributedCaching` 17.0.0, `Grpc.AspNetCore.Server` 2.85.0, `Grpc.AspNetCore.Server.Reflection` 2.85.0, `Google.Protobuf`, `Grpc.Tools` | спільні для всіх сервісів: дворівневий кеш, gRPC-interceptors, reflection, спільний `common.proto` |
| три мікросервіси | `Grpc.AspNetCore` 2.85.0 | gRPC-сервер і генерація серверного коду з `.proto` |
| [Recruitment.Aggregator](src/Recruitment.Aggregator/Recruitment.Aggregator.csproj) | `Grpc.Net.ClientFactory` 2.85.0, `Grpc.Tools` (+ Redis і Protobuf через ServiceDefaults) | `AddGrpcClient`, генерація клієнтів |
| [Recruitment.AppHost](src/Recruitment.AppHost/Recruitment.AppHost.csproj) | `Aspire.Hosting.Redis` | контейнер Redis |

`Microsoft.Extensions.Caching.Memory` окремо не встановлюється: це частина спільного фреймворку ASP.NET Core (`Microsoft.AspNetCore.App`), на який посилаються всі веб-проєкти.

**HTTP/2 для gRPC.** Кожен сервіс обслуговує і REST (через Gateway), і gRPC на тих самих HTTPS-портах. Для цього endpoint Kestrel працює в режимі `Http1AndHttp2`, і протокол узгоджується через ALPN ([приклад](src/VacancyCatalog.Api/appsettings.json)):

```json
"Kestrel": { "EndpointDefaults": { "Protocols": "Http1AndHttp2" } }
```

### 3.2. Redis в AppHost ([AppHost.cs](src/Recruitment.AppHost/AppHost.cs))

```csharp
var redis = builder.AddRedis("redis").WithDataVolume();          // кеш переживає перезапуск AppHost

var catalog = builder.AddDotnetProject("vacancy-catalog-api", "...")
    .WithReference(catalogDb).WaitFor(catalogDb)
    .WithReference(redis).WaitFor(redis)                         // ConnectionStrings__redis — в appsettings адреси немає
    .WithEnvironment("Caching__WarmUp__Enabled", "true");
// так само recruitment-api, talent-profiles-api і aggregator
```

### 3.3. `.proto`-файли

| Файл | Пакет / namespace C# | Де генерується |
|---|---|---|
| [recruitment/common.proto](src/Recruitment.ServiceDefaults/Protos/recruitment/common.proto) | `recruitment.common` / `Recruitment.Grpc.Common`: `DecimalValue` (units + nanos — гроші без втрат), `DateValue` | один раз у ServiceDefaults; інші файли лише імпортують його |
| [catalog.proto](src/VacancyCatalog.Api/Protos/catalog.proto) | `catalog` / `VacancyCatalog.Grpc` | `Server` — у VacancyCatalog.Api, `Client` — в Aggregator |
| [hiring.proto](src/Recruitment.Api/Protos/hiring.proto) | `hiring` / `Hiring.Grpc` | `Server` — у Recruitment.Api, `Client` — в Aggregator |
| [talent.proto](src/TalentProfiles.WebApi/Protos/talent.proto) | `talent` / `TalentProfiles.Grpc` | `Server` — у TalentProfiles.WebApi, `Client` — в Aggregator |

Aggregator не копіює контракти, а посилається на **ті самі** файли сервісів:

```xml
<Protobuf Include="..\VacancyCatalog.Api\Protos\catalog.proto" Link="Protos\catalog.proto" GrpcServices="Client"
          ProtoRoot="..\VacancyCatalog.Api\Protos" AdditionalImportDirs="..\Recruitment.ServiceDefaults\Protos" />
```

**Контрольна точка:** Redis у Dashboard — Running; згенеровані класи (`CatalogService.CatalogServiceBase`, `CatalogService.CatalogServiceClient`, `Vacancy`…) доступні в коді сервісів і Aggregator — рішення збирається.

---

## 4. Частина 2. Локальне кешування (L1)

### 4.1. `IMemoryCache` ([CachingExtensions.cs](src/Recruitment.ServiceDefaults/Caching/CachingExtensions.cs))

Один виклик `builder.AddTwoLevelCache()` у `Program.cs` сервісу реєструє обидва рівні кешу:

```csharp
builder.Services.AddMemoryCache(memory =>
{
    memory.SizeLimit = options.L1SizeLimitKb; // 64 МБ у сервісах (Caching:L1SizeLimitKb); Size кожного запису — у КБ
    memory.CompactionPercentage = 0.25;        // при переповненні звільнити чверть
    memory.TrackStatistics = true;             // для метрик і health check
});
```

* **Витіснення** ([TwoLevelCache.SetL1](src/Recruitment.ServiceDefaults/Caching/TwoLevelCache.cs)): кожен запис має `Size` (розмір JSON у КБ), `AbsoluteExpirationRelativeToNow`, за потреби `SlidingExpiration` і `Priority`. Довідник навичок має `High` — його витісняють останнім.
* **Стиснення:** значення понад 8 КБ (`Caching:CompressionThresholdBytes`) записуються в Redis стиснутими Brotli. У L1 лежить сам об'єкт, без серіалізації.
* L1 існує лише в межах одного процесу. Узгодженість між репліками забезпечують Redis (L2) і pub/sub (§5).

### 4.2. Стратегія: що кешувати і на скільки

| Дані | Ключ | L1 | L2 | Чому так |
|---|---|---|---|---|
| картка вакансії | `catalog:vacancy:{id}` | 5 хв, sliding 1 хв | 30 хв | читають найчастіше (сайт, Aggregator), змінюють рідко; sliding тримає в пам'яті лише «гарячі» картки |
| сторінка списку вакансій | `catalog:vacancies:{версія}:{хеш запиту}` | 30 с | 2 хв | комбінацій фільтрів багато, тож TTL короткий; інвалідація — зміною версії |
| довідник навичок | `catalog:skills:{all\|категорія}` | 10 хв | 1 год | довідник: змінюється рідко, absolute expiration |
| статистика співбесід | `talent:interview-stats` | 30 с | 5 хв | агрегат по всіх нотатках, дорогий запит до MongoDB |
| нотатки співбесід заявки (gRPC) | `talent:application:{id}:interviews` | 30 с | 5 хв | їх читає Aggregator для кожної картки |
| картка заявки, воронка (Aggregator) | `aggregator:application:{id}:card`, `aggregator:vacancy:{id}:pipeline` | — | 30 с | складені з трьох сервісів, коротший TTL за кеші джерел |

**Не кешується свідомо:**
* **Hiring:** статуси заявок змінюються постійно, а кандидат — це персональні дані (email, телефон). Їм не місце в спільному Redis.
* **Резюме в Talent:** містять ПІБ і контакти кандидата.

Ключі мають префікс сервісу (`catalog:`, `talent:`, `aggregator:`), тож сервіси не заважають один одному в спільному Redis, а інвалідація за ключем однозначна.

**Cache-aside** реалізовано один раз, у [TwoLevelCache.GetOrCreateAsync](src/Recruitment.ServiceDefaults/Caching/TwoLevelCache.cs): L1 → L2 → джерело, а на зворотному шляху заповнюються обидва рівні. Сервіси підключають його **декораторами** над наявною бізнес-логікою, тож самі сервіси BLL не змінювались. Приклад — [CachingVacancyService](src/VacancyCatalog.Api/Caching/CachingVacancyService.cs) над `IVacancyService` з Лаб. 03:

```csharp
public Task<VacancyDetailsDto> GetByIdAsync(long id, CancellationToken ct) =>
    cache.GetOrCreateAsync(CatalogCacheKeys.Vacancy(id), _ => inner.GetByIdAsync(id, ct)!, CatalogCache.VacancyPolicy, ct)!;

public Task<VacancyDetailsDto> ChangeSalaryAsync(long id, ChangeSalaryDto input, CancellationToken ct) =>
    invalidation.WriteAsync(() => inner.ChangeSalaryAsync(id, input, ct), [id], "VacancySalaryChanged");
```

Реєстрація — `builder.Services.Decorate<IVacancyService, CachingVacancyService>()` ([CatalogCachingExtensions.cs](src/VacancyCatalog.Api/Caching/CatalogCachingExtensions.cs)). REST-контролер і gRPC-сервіс отримують той самий кешований сервіс.

### 4.3. Інвалідація при записі ([CatalogCacheInvalidation.cs](src/VacancyCatalog.Api/Caching/CatalogCacheInvalidation.cs))

* Інвалідація виконується **синхронно**: одразу після `SaveChanges`, до відповіді клієнтові. Наступний GET гарантовано йде в базу.
* **Що інвалідується:** POST/PUT/DELETE вакансії прибирає її картку й змінює **версію сімейства списків** (`catalog:vacancies:version`). Версія входить у ключ кожної сторінки списку, тож одна зміна «інвалідує» всі комбінації фільтрів: старі записи більше не читаються й зникають за TTL. Видалення компанії інвалідує картки всіх її вакансій.
* **Якщо запис не вдався:** відомі відмови (валідація, 404, 409) кеш не чіпають. Інвалідація відбувається лише тоді, коли дані могли змінитися.
* Інвалідація логується з причиною й ключами та публікується в Redis pub/sub (§5.3).

```
INFO Cache invalidated ["catalog:vacancy:1"], reason VacancySalaryChanged
INFO Cache version catalog:vacancies:version bumped to 1a23d6ef8ced27b, reason VacancySalaryChanged
```

### 4.4. Логування й статистика

| Подія | Рівень | Приклад (з [logs-cache-catalog.txt](docs/lab06/logs-cache-catalog.txt)) |
|---|---|---|
| попадання — ключ, рівень, розмір, скільки лишилось жити | Debug | `Cache hit catalog:vacancy:1 on L1 (vacancy, http): 1930 bytes, expires in 299 s` |
| промах — час джерела, розмір, TTL обох рівнів | Debug | `Cache miss catalog:vacancy:1 (vacancy, http): loaded from source in 17.3 ms, stored 1930 bytes (L1 TTL 300 s, L2 TTL 1800 s)` |
| інвалідація — ключі й причина | Information | `Cache invalidated ["catalog:vacancy:1"], reason VacancySalaryChanged` |
| збій Redis | Warning | `L2 cache (Redis) failed on get of …: TimeoutException. Bypassing Redis for 15 s (L1 -> source)` |

У кожному записі є структуровані властивості `CacheKey`, `CacheLevel`, `CacheEntry`, `Transport` (http/grpc), `SizeBytes`. Попадання для gRPC і HTTP видно окремо.

**Статистика в health check** ([CacheHealthCheck.cs](src/Recruitment.ServiceDefaults/Caching/CacheHealthCheck.cs), `/health` → перевірка `cache`; [приклад](docs/lab06/health-after-demo.txt)):

```json
{"name":"cache","status":"Healthy","description":"L1 + RedisCacheImpl","data":{"l1.entries":2,"l1.sizeKb":4,
 "l1.hits":2238,"l1.misses":17,"l1.hitRatio":0.9925,"l2.backend":"RedisCacheImpl","l2.hits":8,"l2.misses":9,
 "l2.hitRatio":0.4706,"l2.errors":2,"l2.pendingInvalidations":0,"invalidations":8,"evictions":14,"pubsub":"subscribed"}}
```

**Контрольна точка:** другий GET тієї самої вакансії не виконує SQL, а GET після PUT повертає нові дані ([§10](#10-самоперевірка)).

---

## 5. Частина 3. Redis і дворівневий кеш

### 5.1. Підключення

`AddTwoLevelCache()` викликає `builder.AddRedisDistributedCache("redis")`. Ім'я збігається з ресурсом AppHost; повторні з'єднання й трасування команд Redis налаштовує Aspire-інтеграція.

Типовий health check інтеграції вимкнено, а замість нього стоїть власний `cache`. Причина: недоступний Redis має давати **Degraded**, а не Unhealthy, бо сервіс працює далі.

Без рядка підключення (тести, запуск без Aspire) L2 — це пам'ять процесу (`AddDistributedMemoryCache`); код той самий.

### 5.2. Як працюють рівні разом ([TwoLevelCache.cs](src/Recruitment.ServiceDefaults/Caching/TwoLevelCache.cs))

* **L1 → L2 → база.** L2-попадання копіюється в L1, а дані з бази записуються в обидва рівні. Робота з Redis іде через `IDistributedCache`, значення — JSON (System.Text.Json).
* **L1 завжди живе менше, ніж L2** (5 хв / 30 хв, 30 с / 2 хв…). Інакше копія в пам'яті одного екземпляра пережила б оновлення в Redis.
* **Pub/sub для L1** ([CacheInvalidationBus.cs](src/Recruitment.ServiceDefaults/Caching/CacheInvalidationBus.cs)). Кожна інвалідація публікується в канал `recruitment:cache:invalidations`. Усі екземпляри всіх сервісів прибирають ці ключі зі свого L1, а Aggregator прибирає агрегати, зібрані з цих даних (§7.4).
* **Прогрівання** ([CatalogCacheWarmupService.cs](src/VacancyCatalog.Api/Caching/CatalogCacheWarmupService.cs), `BackgroundService`). Після `ApplicationStarted`, а далі кожні 10 хв, у кеш завантажуються довідник навичок і 50 найсвіжіших відкритих вакансій. Дані йдуть через ті самі кешовані сервіси, тож ключі й TTL збігаються з тими, що створюють звичайні запити. Тому `GET /api/skills` одразу після старту — `HIT-L1`.

**L2-попадання в живому прогоні** ([l2-output.txt](docs/lab06/l2-output.txt)): запис L1 статистики співбесід прострочено (30 с), а в Redis він ще є.

```
== GET /api/interview-notes/stats/by-vacancy -> 200 0.004437s  [lab06-l2-2] X-Cache: interview-stats=HIT-L1
... чекаємо 35 с: запис L1 прострочено, у Redis він ще є
== GET /api/interview-notes/stats/by-vacancy -> 200 0.017772s  [lab06-l2-3] X-Cache: interview-stats=HIT-L2
== GET /api/interview-notes/stats/by-vacancy -> 200 0.011505s  [lab06-l2-4] X-Cache: interview-stats=HIT-L1
```

### 5.3. Redis недоступний — сервіс працює далі

* Кожна операція з Redis чекає не довше `Caching:L2Timeout` (1 с).
* Після збою L2 пропускається на `Caching:L2BreakDuration` (15 с) — це circuit breaker. Запити йдуть L1 → база без затримок.
* Інвалідації, які не вдалося виконати в Redis, ставляться в чергу. Щойно Redis повертається, вони виконуються першими — інакше Redis віддав би застарілу картку.

Живий прогін: [redis-down-output.txt](docs/lab06/redis-down-output.txt), логи — [logs-redis-down.txt](docs/lab06/logs-redis-down.txt).

```
##### REDIS ЗУПИНЕНО (redis-nqupheve): сервіси відповідають далі — L1 і база, без помилок
== GET /api/vacancies/1 -> 200 0.008070s  X-Cache: vacancy=HIT-L1
== PUT /api/vacancies/1/salary -> 200 1.021246s          ← один таймаут Redis (1 с), далі L2 пропускається
== GET /api/vacancies/1 -> 200 0.007321s  X-Cache: vacancy=MISS
health vacancy-catalog-api: Degraded | "Redis is not connected: lookups go L1 -> database." … "l2.pendingInvalidations":2
##### REDIS ЗАПУЩЕНО знову
INFO L2 cache (Redis) is back: 2 pending invalidations applied
health vacancy-catalog-api: Healthy
```

### 5.4. Порівняння з HybridCache

`HybridCache` (`Microsoft.Extensions.Caching.Hybrid`) теж поєднує L1 і L2. Як радить методичка, тут схему реалізовано вручну, щоб показати механізм.

**Чого немає порівняно з HybridCache:** захисту від stampede. Кілька одночасних промахів того самого ключа підуть у базу паралельно, а HybridCache об'єднав би їх в одне звернення.

**Чого немає в HybridCache з коробки:**
* інвалідації L1 між екземплярами через pub/sub;
* circuit breaker для Redis із відкладеними інвалідаціями;
* ознаки `X-Cache` / `x-cache` для клієнта;
* окремих метрик для L1 і L2.

---

## 6. Частина 4. gRPC-контракти й сервіси

### 6.1. Контракти

Фрагмент [catalog.proto](src/VacancyCatalog.Api/Protos/catalog.proto):

```protobuf
syntax = "proto3";
package catalog;
option csharp_namespace = "VacancyCatalog.Grpc";
import "google/protobuf/timestamp.proto";
import "recruitment/common.proto";

// Читання каталогу для внутрішніх сервісів (Aggregator). Зовнішні клієнти користуються REST.
service CatalogService {
  rpc GetVacancy (GetVacancyRequest) returns (Vacancy);                                  // NOT_FOUND, INVALID_ARGUMENT
  rpc GetVacanciesByIds (GetVacanciesByIdsRequest) returns (GetVacanciesByIdsResponse);  // до 100 id, missing_ids
  rpc ListSkills (ListSkillsRequest) returns (ListSkillsResponse);
}

message Vacancy {
  int64 id = 1;
  string title = 2;
  …
  optional string city = 9;                         // optional: «не задано» ≠ ""
  recruitment.common.DecimalValue salary_min = 10;  // гроші — units + nanos, не double
  Currency currency = 12;
  google.protobuf.Timestamp published_at = 14;      // відсутній — чернетка
  repeated VacancySkill skills = 15;
}

enum Currency { CURRENCY_UNSPECIFIED = 0; CURRENCY_USD = 1; CURRENCY_EUR = 2; CURRENCY_UAH = 3; }
```

Принципи, однакові для всіх трьох контрактів:

* **Номери полів не змінюються після публікації.** Саме вони визначають бінарний формат. Що стається при зміні — §10, перевірка 5.
* **Enum:** нульове значення — `*_UNSPECIFIED`, бо в proto3 нуль означає «не задано». У C# префікс прибирається (`CURRENCY_USD` → `Currency.Usd`).
* **Відсутні значення:** `optional` там, де «немає» відрізняється від нуля чи порожнього рядка (`score`, `city`, `headline`). Для дат — `Timestamp`.
* **Без персональних даних там, де вони не потрібні:** Talent не передає контакти кандидата.

### 6.2. Реалізація сервісів

| Сервіс | Реалізація | Мапінг | Помилки → `RpcException` |
|---|---|---|---|
| Catalog | [CatalogGrpcService.cs](src/VacancyCatalog.Api/GrpcServices/CatalogGrpcService.cs) | [CatalogGrpcMapping.cs](src/VacancyCatalog.Api/GrpcServices/CatalogGrpcMapping.cs) | [CatalogGrpcExceptionMapper.cs](src/VacancyCatalog.Api/GrpcServices/CatalogGrpcExceptionMapper.cs) |
| Hiring | [HiringGrpcService.cs](src/Recruitment.Api/GrpcServices/HiringGrpcService.cs) | [HiringGrpcMapping.cs](src/Recruitment.Api/GrpcServices/HiringGrpcMapping.cs) | [HiringGrpcExceptionMapper.cs](src/Recruitment.Api/GrpcServices/HiringGrpcExceptionMapper.cs) |
| Talent | [TalentGrpcService.cs](src/TalentProfiles.WebApi/GrpcServices/TalentGrpcService.cs) (через MediatR, як контролери) | там само | [TalentGrpcExceptionMapper.cs](src/TalentProfiles.WebApi/GrpcServices/TalentGrpcExceptionMapper.cs) |

* **gRPC-сервіс — адаптер над тією самою бізнес-логікою, що й REST-контролер.** Залежності приходять через конструктор, `context.CancellationToken` передається далі. Вхідні дані валідуються (`id <= 0` → `INVALID_ARGUMENT`, пакет до 100 id).
* **Доменні винятки мапить серверний interceptor через `IGrpcExceptionMapper` сервісу:**

  | Виняток | Статус gRPC |
  |---|---|
  | не знайдено | `NotFound` |
  | валідація | `InvalidArgument` |
  | дублікат | `AlreadyExists` |
  | конфлікт версій | `Aborted` |
  | порушене бізнес-правило | `FailedPrecondition` |
  | MongoDB недоступна | `Unavailable` |

  Невідомий виняток стає `Internal` без внутрішніх подробиць, а повний стек іде в лог.

### 6.3. Реєстрація ([GrpcExtensions.cs](src/Recruitment.ServiceDefaults/Grpc/GrpcExtensions.cs))

```csharp
builder.AddGrpcServerDefaults();                                   // AddGrpc + GrpcServerInterceptor (логи, метрики, помилки, x-cache)
builder.Services.AddSingleton<IGrpcExceptionMapper, CatalogGrpcExceptionMapper>();
…
app.MapGrpcService<CatalogGrpcService>();
app.MapGrpcReflectionInDevelopment();                              // grpcurl / Postman бачать сервіси лише в Development
```

### 6.4. Кешування на рівні gRPC

* **Каталог:** gRPC-сервіс викликає той самий декорований `IVacancyService`, що й REST. Кеш спільний для обох протоколів, без дублювання коду: у [trace-логах](docs/lab06/logs-grpc-trace.txt) gRPC-виклик `GetVacancy` отримує `HIT-L1` для картки, яку щойно поклав у кеш REST-запит.
* **Talent:** `ListApplicationInterviews` кешується в самому gRPC-сервісі (ключ із параметра запиту). Інвалідують його команди нотаток.
* **Окремо для gRPC і HTTP:** попадання логуються й рахуються з тегом `cache.transport = grpc | http`.
* **Ознака попадання для клієнта:** у REST — заголовок `X-Cache`, у gRPC — trailer `x-cache` ([GrpcServerInterceptor](src/Recruitment.ServiceDefaults/Grpc/GrpcServerInterceptor.cs)). Aggregator показує його в `sources[].cache`.

**Контрольна точка:** gRPC-виклик для неіснуючого id повертає `NotFound`, а не `Unknown`/`Internal`. Це видно в логах ([logs-grpc-trace.txt](docs/lab06/logs-grpc-trace.txt)) і в тестах `*GrpcTests`:

```
recruitment-api  WARN gRPC hiring.HiringService/GetApplication from ipv6:[::1]:60749 -> NotFound in 8.5 ms
aggregator       DEBU gRPC call hiring.HiringService/GetApplication -> NotFound in 38 ms
aggregator       INFO recruitment-api responded in 38 ms via grpc (application 999999: not found, cache: n/a)   → 404 ProblemDetails
```

---

## 7. Частина 5. Aggregator на gRPC

### 7.1. gRPC-клієнти ([UpstreamRegistration.cs](src/Recruitment.Aggregator/Clients/UpstreamRegistration.cs))

```csharp
services.AddGrpcClient<CatalogService.CatalogServiceClient>(o => o.Address = new Uri("https://vacancy-catalog-api"))
    .AddInterceptor<GrpcClientInterceptor>()                 // span, метрика rpc.client.duration, лог
    .ConfigureChannel(channel =>
    {
        channel.ServiceConfig = new ServiceConfig { MethodConfigs = { new MethodConfig
        {
            Names = { MethodName.Default },
            RetryPolicy = new RetryPolicy { MaxAttempts = 2, InitialBackoff = TimeSpan.FromMilliseconds(200),
                                            MaxBackoff = TimeSpan.FromSeconds(1), BackoffMultiplier = 2,
                                            RetryableStatusCodes = { StatusCode.Unavailable } },
        } } };
        channel.ThrowOperationCanceledOnCancellation = true;
    })
    .RemoveAllResilienceHandlers();
```

* **Адреса — логічне ім'я ресурсу AppHost.** Реальну адресу підставляє service discovery, так само як для HttpClient у Лаб. 05. gRPC-клієнти створюються фабрикою HttpClient, тож отримують обробники ServiceDefaults: service discovery, телеметрію і `CorrelationIdHandler`.
* **Канал:** на кожен сервіс один HTTP/2-канал. Паралельні виклики мультиплексуються в одному з'єднанні.
* **Resilience засобами gRPC:**
  * deadline кожного виклику — 3 с (`Aggregator:GrpcDeadline`); він передається серверу в `grpc-timeout`, тож сервер теж припиняє роботу, на яку вже ніхто не чекає;
  * один повтор лише для `UNAVAILABLE`.

  Стандартний HTTP resilience handler для gRPC-клієнтів прибрано: повтор POST із потоковим тілом і власні таймаути конфліктували б із deadline каналу.

### 7.2. Два транспорти за одним інтерфейсом ([UpstreamSources.cs](src/Recruitment.Aggregator/Clients/UpstreamSources.cs))

* **Однакова поведінка для агрегатора.** `IHiringSource`, `ICatalogSource` і `ITalentProfilesSource` мають по дві реалізації: gRPC ([GrpcSources/](src/Recruitment.Aggregator/Clients/GrpcSources/)) і REST-клієнти Лаб. 05 ([UpstreamClients.cs](src/Recruitment.Aggregator/Clients/UpstreamClients.cs)). Обидві повертають ті самі записи, тож [RecruitmentAggregator](src/Recruitment.Aggregator/Aggregation/RecruitmentAggregator.cs) не знає, яким протоколом прийшли дані. gRPC-реалізації перетворюють proto-повідомлення на ці записи: enum стає рядком із тим самим іменем, що в REST, `DecimalValue` — `decimal`.
* **Вибір транспорту:**
  * за замовчуванням — gRPC (`Aggregator:Transport`);
  * у Development заголовок `X-Aggregator-Transport: http` перемикає окремий запит на REST (`Aggregator:AllowTransportOverride`). Саме так виміряно порівняння в §9.

### 7.3. Паралельні виклики й часткові відмови

* **Паралельність.** Логіка агрегації з Лаб. 05 не змінилася: незалежні виклики запускаються одночасно, і `Task.WhenAll` чекає на всі. Кожен виклик загорнуто в `CallAsync`, який логує тривалість, транспорт і відповідь кешу сервісу.
* **Помилки gRPC стають попередженнями:**

  | Статус | Що бачить клієнт |
  |---|---|
  | `NOT_FOUND` | `null` (як 404 у REST) |
  | `DEADLINE_EXCEEDED` | `timeout` |
  | `UNAVAILABLE` при невдалому з'єднанні | `connection failed` |
  | інше | `gRPC <код>` |

  Скасування запиту клієнтом зупиняє вихідні виклики, а не перетворюється на попередження.
* **Узгодженість.** У відповідь потрапляють лише дані, що належать цій заявці чи вакансії.

У `sources[]` тепер видно транспорт і відповідь кешу кожного сервісу ([demo-output.txt](docs/lab06/demo-output.txt)):

```json
{"service":"vacancy-catalog-api","resource":"vacancy 1","status":"ok","elapsedMs":7,"transport":"grpc","cache":"vacancy=HIT-L1"}
{"service":"talent-profiles-api","resource":"interview notes of application 1","status":"ok","elapsedMs":8,"transport":"grpc","cache":"application-interviews=HIT-L1"}
```

**Контрольна точка: зупинка каталогу дає часткову відповідь.** Процес vacancy-catalog-api завершено; живий прогін — [partial-catalog-down.txt](docs/lab06/partial-catalog-down.txt):

```
== GET /api/aggregator/applications/1/full (no-cache) -> 200 3.041556s  X-Cache: aggregator-card=BYPASS
"warnings":["vacancy-catalog-api is unavailable: vacancy 1 was not loaded (timeout)."]
  {"service":"vacancy-catalog-api","resource":"vacancy 1","status":"unavailable","elapsedMs":3031,"error":"timeout","transport":"grpc"}
  … решта чотири джерела — "ok"
== GET -> 200 3.030608s  X-Cache: aggregator-card=MISS     ← часткову картку не збережено
```

### 7.4. Кеш агрегованих відповідей ([AggregatedResponseCache.cs](src/Recruitment.Aggregator/Aggregation/AggregatedResponseCache.cs))

* **Ключі й TTL:** `aggregator:application:{id}:card` і `aggregator:vacancy:{id}:pipeline`, лише Redis (одна копія на всі екземпляри), TTL 30 с (`Aggregator:ResponseCache:Ttl`). Кеш перевіряється **до** паралельних gRPC-викликів.
* **Часткова відповідь не кешується** — хоча б одне джерело `unavailable` означає, що відповідь не записується.
* **Свіжі дані на вимогу:** `Cache-Control: no-cache` від клієнта змушує зібрати відповідь заново й оновити кеш.
* **Ознака для клієнта:** заголовок `X-Cache: aggregator-card=MISS | HIT-L2 | BYPASS | STALE`.
* **Подієва інвалідація** ([AggregatedResponseInvalidation](src/Recruitment.Aggregator/Aggregation/AggregatedResponseCache.cs)): Aggregator підписаний на канал pub/sub і не чекає TTL.

  | Подія сервісу | Що прибирається |
  |---|---|
  | `hiring:application:{id}` — зміна заявки | картка заявки |
  | `hiring:vacancy:{id}:applications` — нова заявка, зміна етапу | воронка вакансії |
  | `talent:application:{id}:interviews` — нотатка співбесіди | картка заявки |
  | `talent:vacancy:{id}:interviews` | воронка вакансії |
  | `catalog:vacancy:{id}` — зміна вакансії | воронка + **нова версія вакансії для карток** |

* **Версія вакансії для карток.** Картка зберігається за id *заявки*, тож подія каталогу не знає, які картки містять цю вакансію. Тому картка пам'ятає версію вакансії, з якою її зібрали. Якщо версія інша, картка вважається застарілою (`STALE`) і збирається заново.

```
== GET /api/aggregator/vacancies/1/pipeline -> 200  X-Cache: aggregator-pipeline=HIT-L2
== PUT /api/vacancies/1/salary -> 200
   aggregator INFO Upstream change (vacancy-catalog-api: VacancySalaryChanged): dropping aggregated responses
                   ["aggregator:vacancy:1:pipeline","aggregator:vacancy:1:version"]
== GET /api/aggregator/vacancies/1/pipeline -> 200  X-Cache: aggregator-pipeline=MISS
== GET /api/aggregator/applications/1/full -> 200   X-Cache: aggregator-card=HIT-L2, aggregator-card=STALE
```

---

## 8. Частина 6. Обсервабіліті

### 8.1. Трасування gRPC

* **Сервер.** `AddAspNetCoreInstrumentation()` створює span `POST /catalog.CatalogService/GetVacancy`. `GrpcServerInterceptor` додає до нього атрибути `rpc.system=grpc`, `rpc.service`, `rpc.method` і `rpc.grpc.status_code`.
* **Клієнт.** `GrpcClientInterceptor` створює span `catalog.CatalogService/GetVacancy` (ActivitySource `Recruitment.Grpc`, підключений у ServiceDefaults) з тими самими атрибутами. Вкладений HTTP/2-запит фіксує `AddHttpClientInstrumentation()`, а заголовок `traceparent` поширюється автоматично.
* **Ієрархія в одному trace:** Gateway → `aggregator GET /api/aggregator/applications/{id}/full` → `BuildApplicationCard` (власний span агрегатора) → gRPC-span клієнта → HTTP POST → серверний span сервісу → SQL / MongoDB / Redis. Якщо картка взята з кешу, SQL-span немає.

Interceptor повертає викликачеві його `Activity.Current`. Без цього паралельні виклики `Task.WhenAll` ставали б нащадками один одного.

### 8.2. Логування gRPC

* **Сервер** ([GrpcServerInterceptor](src/Recruitment.ServiceDefaults/Grpc/GrpcServerInterceptor.cs)): метод, peer, статус і тривалість — `gRPC hiring.HiringService/GetApplication from ipv6:[::1]:60749 -> OK in 10 ms`.
  * Рівень: Information для OK, Warning для помилок клієнта, Error зі stack trace для `Internal`.
  * Структуровані властивості: `GrpcService`, `GrpcMethod`, `GrpcPeer`, `GrpcStatus`, `ElapsedMs`.
* **Клієнт:** Debug-рядок `gRPC call … -> OK in 13.2 ms` і рядок агрегатора `vacancy-catalog-api responded in 6 ms via grpc (vacancy 1: ok, cache: vacancy=HIT-L1)`.

Повний приклад одного запиту через усі сервіси — [logs-grpc-trace.txt](docs/lab06/logs-grpc-trace.txt). В усіх рядках однаковий trace id.

### 8.3. Метрики

| Meter | Інструмент | Теги |
|---|---|---|
| `Recruitment.Cache` ([CacheMetrics.cs](src/Recruitment.ServiceDefaults/Caching/CacheMetrics.cs)) | `cache.hits`, `cache.misses` | `cache.level` (L1/L2), `cache.entry`, `cache.transport` (http/grpc/background) |
| | `cache.hit_ratio` (gauge) | окремо L1 і L2 |
| | `cache.invalidations` | `cache.reason`, `cache.origin` (local/remote) |
| | `cache.evictions` | `cache.eviction_reason` (Expired, Capacity, Removed, Replaced) |
| | `cache.errors` | операція Redis |
| | `cache.operation.duration` (мс) | рівень, операція, результат |
| | `cache.l1.entries`, `cache.l1.size` (КБ) | — |
| `Recruitment.Grpc` ([GrpcTelemetry.cs](src/Recruitment.ServiceDefaults/Grpc/GrpcTelemetry.cs)) | `rpc.server.duration`, `rpc.client.duration` (мс) | `rpc.service`, `rpc.method`, `rpc.grpc.status_code` |

У теги потрапляють лише сімейства ключів (`vacancy`, `skills`), а не самі ключі — інакше кількість часових рядів росла б без меж.

### 8.4. CorrelationId у метаданих gRPC

Окремого коду в Aggregator немає. Метадані gRPC — це заголовки HTTP/2, а `CorrelationIdHandler` з ServiceDefaults додає `X-Correlation-Id` до кожного запиту фабрики HttpClient, отже й до gRPC-викликів. На сервері його читає той самий `CorrelationIdMiddleware`, що й для REST.

Перевірено:
* тестом `Application_card_is_built_over_grpc_with_correlation_id_deadline_and_service_cache_status` — кожен вихідний gRPC-запит несе `X-Correlation-Id` і `grpc-timeout`;
* живими логами: `[lab06-card-3]` є в логах усіх чотирьох сервісів.

### 8.5. Як знайти це в Aspire Dashboard

Скриншоти замінено текстовими доказами (логи з тими самими `X-Correlation-Id` і trace id). Щоб побачити те саме в Dashboard:

1. **Trace повторного запиту без SQL-span.**
   1. Виконайте `bash scripts/demo-lab06.sh`.
   2. Відкрийте **Traces**, ресурс `vacancy-catalog-api`.
   3. Відкрийте два сусідні trace `GET /api/vacancies/1`. У першому (`[lab06-get-1]`, MISS) є span SQL-запиту до бази каталогу, у другому (`[lab06-get-2]`, HIT-L1) — лише HTTP-span на 1–2 мс.
2. **Trace агрегувального запиту з gRPC-spans.**
   1. У **Traces** оберіть `aggregator`.
   2. Відкрийте trace `GET /api/aggregator/applications/1/full` з `[lab06-card-3]`.
   3. Під `BuildApplicationCard` видно п'ять gRPC-spans (`hiring.HiringService/GetApplication`, `catalog.CatalogService/GetVacancy`…) з атрибутами `rpc.*`, а під кожним — серверний span сервісу. Три виклики другої хвилі перекриваються в часі, тобто йдуть паралельно.
3. **Метрика попадань у кеш.** **Metrics** → `vacancy-catalog-api` → `Recruitment.Cache` → `cache.hits` (фільтр `cache.level = L1`). Поруч — `cache.hit_ratio` і `rpc.server.duration`.
4. **CorrelationId.** **Structured logs** → фільтр `CorrelationId = lab06-card-3`. Записи всіх сервісів, включно з `gRPC … -> OK`.

---

## 9. Порівняння HTTP і gRPC

Те саме агрегування картки заявки (5 викликів трьох сервісів, `Task.WhenAll`), той самий процес Aggregator, ті самі кеші сервісів. Відрізняється лише транспорт: REST-клієнти Лаб. 05 (HTTPS, HTTP/1.1) або gRPC (HTTPS, HTTP/2). `Cache-Control: no-cache` вимикає кеш агрегатів, тож кожен запит справді звертається до сервісів. Транспорти чергуються, а перед вимірюванням був прогрів. Усе на одній машині.

**Послідовні запити**, 100 кожним транспортом ([bench-http-vs-grpc.txt](docs/lab06/bench-http-vs-grpc.txt)):

| Метрика | gRPC | HTTP (Лаб. 05) | Різниця |
|---|---|---|---|
| відповідь Aggregator через Gateway, середнє | **13.8 мс** | 16.6 мс | −17 % |
| p50 | **12.6 мс** | 14.8 мс | −15 % |
| p95 | **21.0 мс** | 25.7 мс | −18 % |
| сума 5 викликів сервісів, середнє | 10.9 мс | 12.1 мс | −10 % |
| найдовший виклик (критичний шлях), середнє | 3.6 мс | 3.8 мс | ≈ |

**Окремі виклики**, середнє, мс:

| Виклик | gRPC | HTTP | Пояснення |
|---|---|---|---|
| application | 3.0 | 2.3 | без кешу з обох боків |
| candidate | 2.7 | 2.5 | без кешу з обох боків |
| vacancy | 1.3 | 1.2 | `HIT-L1` з обох боків |
| interview notes | **1.1** | 3.7 | gRPC-метод кешується, REST-ендпоінт — загальний список із фільтрами, без кешу |
| resume | 2.9 | 2.4 | без кешу з обох боків |

**Під навантаженням**, 300 запитів, 20 паралельних клієнтів, два раунди ([load-http-vs-grpc.txt](docs/lab06/load-http-vs-grpc.txt)):

| Раунд | gRPC: avg / p50 / p95 | HTTP: avg / p50 / p95 |
|---|---|---|
| 1 | **16.3 / 15.5 / 20.8 мс** | 22.0 / 18.7 / 41.5 мс |
| 2 | **16.2 / 15.5 / 20.1 мс** | 19.3 / 18.7 / 23.4 мс |

Пропускна здатність однакова (~77 запитів/с). Її обмежує клієнт (окремий процес curl на запит), а не сервер, тож показові саме затримки.

**Висновки** (чесно, на localhost із маленькими відповідями):

* Запит агрегування через gRPC швидший на 15–18 % за середнім і p95. Під паралельним навантаженням хвіст затримок у gRPC стабільніший: p95 близько 20 мс проти 23–41 мс.
* Окремий виклик на localhost триває 1–3 мс у **обох** протоколах; один і той самий запит без кешу через gRPC навіть трохи повільніший (на 0.2–0.7 мс). Переваги gRPC проявляються не тут. Вони в такому:
  * компактний бінарний формат і відсутність JSON-парсингу — помітно на великих відповідях і в мережі між машинами;
  * мультиплексування HTTP/2 в одному з'єднанні замість пулу HTTP/1.1-з'єднань — менше TLS-рукостискань і стабільніші затримки під навантаженням, що й видно за p95;
  * контракт `.proto` замість ручних DTO — помилка невідповідності типів ловиться під час збирання.
* Найбільший виграш у цьому вимірюванні дав gRPC-рівневий кеш нотаток співбесід: 1.1 проти 3.7 мс. Це наслідок Частини 4.4, а не самого транспорту.
* **Кеш агрегатів** прибирає всі 5 викликів сервісів: у логах запиту `[lab06-card-2]` після `Cache hit aggregator:application:1:card on L2` немає жодного gRPC-виклику. На localhost це не швидше за прогріту збірку: 27 мс в Aggregator (перше читання ключа з Redis) проти ~14 мс у бенчмарку. Виграш тут — у навантаженні на сервіси й бази. Час він скорочує там, де джерела повільні: холодна збірка тієї самої картки (`[lab06-card-1]`, MISS) тривала 1.6 с ([demo-output.txt](docs/lab06/demo-output.txt)).

---

## 10. Самоперевірка

Пункти «Перед здачею перевірте себе» з методички — у живому прогоні й тестах.

| # | Перевірка | Результат | Докази |
|---|---|---|---|
| 1 | двічі поспіль той самий запис — у другому немає SQL | `[lab06-get-1]`: `Executed DbCommand … SELECT …` + `Cache miss`; `[lab06-get-2]`, `[lab06-get-3]`: лише `Cache hit … on L1`, жодного `Executed DbCommand`, 1–2 мс | [logs-cache-catalog.txt](docs/lab06/logs-cache-catalog.txt); тест `EndToEndApiTests.Second_read_does_not_query_the_database_and_update_is_visible_immediately` (рахує SQL-команди interceptor-ом EF Core) |
| 2 | PUT → наступний GET повертає нові дані | `PUT /api/vacancies/1/salary` → `Cache invalidated ["catalog:vacancy:1"]` → GET: `X-Cache: vacancy=MISS`, `salaryMax` = щойно записане значення | [demo-output.txt](docs/lab06/demo-output.txt) §1; [logs-cache-catalog.txt](docs/lab06/logs-cache-catalog.txt) |
| 3 | зупинений Redis — сервіс працює далі | усі запити 200; одна затримка 1 с (таймаут L2), далі L1 → база; health = Degraded; після запуску — відкладені інвалідації виконано, Healthy | [redis-down-output.txt](docs/lab06/redis-down-output.txt), [logs-redis-down.txt](docs/lab06/logs-redis-down.txt); тести `TwoLevelCacheTests` (недоступний L2, circuit breaker, відкладені інвалідації) |
| 4 | тривалість агрегування до й після gRPC | gRPC: 13.8 мс середнє / 21.0 мс p95; HTTP: 16.6 / 25.7 мс | [§9](#9-порівняння-http-і-grpc) |
| 5 | змінити номер поля лише на сервері — клієнт читає некоректно | див. нижче | [ProtoCompatibilityTests](tests/Recruitment.Platform.Tests/Grpc/ProtoCompatibilityTests.cs), `AggregatorGrpcTests.Renumbered_field_on_the_server_breaks_the_client_silently` |

**Перевірка 5 — що відбувається при зміні номера поля.** Сервер відповідає байтами, закодованими так, ніби в `catalog.proto` записано `int64 id = 100;` замість `int64 id = 1;`.

* **Виняток не виникає.** Клієнт поля 100 не знає, тож пропускає його й зберігає як невідоме. `Vacancy.Id` стає `0`, решта полів на місці.
* **Ламаються дані, а не виклик.** Перевірка узгодженості агрегатора відкидає вакансію з попередженням `vacancy-catalog-api returned vacancy 0 instead of 3; ignored.` Без такої перевірки клієнт тихо показав би вакансію «0».
* **Зміна типу поля** (той самий номер, інше кодування) дає той самий ефект. **Додавання** нового поля з новим номером безпечне: старий клієнт його ігнорує.

---

## 11. Автоматичні тести

`dotnet test Recruitment.sln` — **300 тестів, усі зелені**:

| Проєкт | Тестів | Нове в Лаб. 06 |
|---|---|---|
| [Recruitment.Platform.Tests](tests/Recruitment.Platform.Tests) | 66 | дворівневий кеш ([TwoLevelCacheTests](tests/Recruitment.Platform.Tests/Caching/TwoLevelCacheTests.cs): L1/L2, TTL, недоступний Redis, circuit breaker, відкладені інвалідації, стиснення, метрики), **справжній Redis** через Testcontainers ([RedisCacheIntegrationTests](tests/Recruitment.Platform.Tests/Caching/RedisCacheIntegrationTests.cs): pub/sub між двома «репліками»), [AggregatorGrpcTests](tests/Recruitment.Platform.Tests/Aggregator/AggregatorGrpcTests.cs) (весь Aggregator у пам'яті з gRPC-клієнтами, retry, deadline, CorrelationId, кешем агрегатів і подіями), [ProtoCompatibilityTests](tests/Recruitment.Platform.Tests/Grpc/ProtoCompatibilityTests.cs), [ProtoConversionTests](tests/Recruitment.Platform.Tests/Grpc/ProtoConversionTests.cs) |
| [VacancyCatalog.Tests](tests/VacancyCatalog.Tests) | 86 | [CatalogGrpcTests](tests/VacancyCatalog.Tests/GrpcApi/CatalogGrpcTests.cs) (gRPC через TestServer: дані, NotFound, InvalidArgument, пакет, trailer `x-cache`), [CatalogCachingTests](tests/VacancyCatalog.Tests/Caching/CatalogCachingTests.cs) (декоратори й інвалідація), SQL-лічильник у [EndToEndApiTests](tests/VacancyCatalog.Tests/Integration/EndToEndApiTests.cs) |
| [Recruitment.Tests](tests/Recruitment.Tests) | 50 | [HiringGrpcTests](tests/Recruitment.Tests/GrpcApi/HiringGrpcTests.cs), [ApplicationChangeNotifierTests](tests/Recruitment.Tests/Unit/ApplicationChangeNotifierTests.cs) |
| [TalentProfiles.Tests](tests/TalentProfiles.Tests) | 98 | [TalentGrpcTests](tests/TalentProfiles.Tests/Api/TalentGrpcTests.cs) |

**Як тестується gRPC без мережі:**
* **Сервіси:** справжній gRPC-клієнт поверх TestServer, допоміжний клас [tests/Shared/GrpcTestClient.cs](tests/Shared/GrpcTestClient.cs).
* **Aggregator:** працює весь (Program.cs, DI, gRPC-канали, interceptor, retry, deadline, обробники ServiceDefaults), а мережу замінює підставний обробник. Він відповідає справжніми кадрами gRPC — [GrpcWire.cs](tests/Recruitment.Platform.Tests/Support/GrpcWire.cs): 5-байтовий префікс + protobuf, статус у trailers.

---

## 12. Що здається і робота з Git

**Що здається:**
* **Репозиторій:** https://github.com/NatalieShostak6/Recruitment2, гілка `lab-06`: `.proto`-контракти, кешування, gRPC-клієнти Aggregator.
* **Замість знімків екрана — текстові докази** з живого прогону ([docs/lab06/](docs/lab06)):
  * trace повторного запиту без SQL — [logs-cache-catalog.txt](docs/lab06/logs-cache-catalog.txt);
  * агрегувальний запит із gRPC-викликами в одному trace — [logs-grpc-trace.txt](docs/lab06/logs-grpc-trace.txt);
  * лічильники попадань у кеш — [health-after-demo.txt](docs/lab06/health-after-demo.txt).

  Як побачити те саме в Dashboard — §8.5.
* **Порівняння HTTP і gRPC** — §9.

**Гілки.** Кожна лабораторна — окрема гілка; система перевірки бере коміти від відгалуження до кінця гілки:

* `lab-06` відгалужено від `lab-05`, бо Лаб. 05 ще не злита в `main` (PR #4 відкритий).
* Роботу виконано у feature-гілках (`feature/lab06-catalog-grpc`, `-hiring-grpc`, `-talent-grpc`, `-aggregator-grpc`, `-docs`), злитих у `lab-06` через `--no-ff`. На GitHub опубліковано лише `lab-06`.
* **Перед здачею Лаб. 06** злийте PR #4 (`lab-05` → `main`) кнопкою **«Create a merge commit»** — не squash і не rebase. Тоді `main..lab-06` міститиме лише коміти Лаб. 06. Squash створив би новий коміт, і коміти Лаб. 05 знову потрапили б у діапазон.
* Лаб. 06 здається **до** злиття `lab-06` у `main`.

---

## 13. Відповідність критеріям приймання

| Критерій | Де реалізовано | Перевірка |
|---|---|---|
| Локальний кеш через `IMemoryCache` з обмеженням розміру й політиками витіснення | [CachingExtensions.cs](src/Recruitment.ServiceDefaults/Caching/CachingExtensions.cs) (`SizeLimit`, `CompactionPercentage`), [TwoLevelCache.SetL1](src/Recruitment.ServiceDefaults/Caching/TwoLevelCache.cs) (Size, absolute/sliding, priority), [CatalogCache.cs](src/VacancyCatalog.Api/Caching/CatalogCache.cs) | `TwoLevelCacheTests`, §4 |
| Redis через AppHost, підключений через Aspire-інтеграцію | [AppHost.cs](src/Recruitment.AppHost/AppHost.cs) (`AddRedis().WithDataVolume()`, `WithReference`, `WaitFor`), `AddRedisDistributedCache("redis")` | health `L1 + RedisCacheImpl`, `pubsub: subscribed` |
| Розподілений кеш через `IDistributedCache` з Redis для спільних даних | [TwoLevelCache.cs](src/Recruitment.ServiceDefaults/Caching/TwoLevelCache.cs) (JSON, префікси, Brotli), кеш агрегатів | `RedisCacheIntegrationTests`, `HIT-L2` у [l2-output.txt](docs/lab06/l2-output.txt) |
| Дворівневий кеш: `IMemoryCache` — L1, Redis — L2 | [TwoLevelCache.cs](src/Recruitment.ServiceDefaults/Caching/TwoLevelCache.cs), [CacheInvalidationBus.cs](src/Recruitment.ServiceDefaults/Caching/CacheInvalidationBus.cs) | §5, `X-Cache: HIT-L1 / HIT-L2 / MISS` |
| Контракти Protocol Buffers для доменних сутностей | [catalog.proto](src/VacancyCatalog.Api/Protos/catalog.proto), [hiring.proto](src/Recruitment.Api/Protos/hiring.proto), [talent.proto](src/TalentProfiles.WebApi/Protos/talent.proto), [common.proto](src/Recruitment.ServiceDefaults/Protos/recruitment/common.proto) | збирання |
| gRPC-сервіси з перетворенням моделей і `RpcException` | `*GrpcService.cs`, `*GrpcMapping.cs`, `*GrpcExceptionMapper.cs`, [GrpcServerInterceptor](src/Recruitment.ServiceDefaults/Grpc/GrpcServerInterceptor.cs) | `CatalogGrpcTests`, `HiringGrpcTests`, `TalentGrpcTests` |
| Типізовані gRPC-клієнти Aggregator для всіх сервісів із service discovery | [UpstreamRegistration.cs](src/Recruitment.Aggregator/Clients/UpstreamRegistration.cs) | `AggregatorGrpcTests`, [logs-grpc-trace.txt](docs/lab06/logs-grpc-trace.txt) |
| Паралельні gRPC-виклики `Task.WhenAll` з частковими відмовами | [RecruitmentAggregator.cs](src/Recruitment.Aggregator/Aggregation/RecruitmentAggregator.cs) | `Independent_grpc_calls_run_in_parallel`, `Unavailable_service_is_retried_once_then_gives_partial_response`, [partial-catalog-down.txt](docs/lab06/partial-catalog-down.txt) |
| OpenTelemetry трасує gRPC зі зв'язками батько–нащадок | [GrpcClientInterceptor](src/Recruitment.ServiceDefaults/Grpc/GrpcClientInterceptor.cs), [GrpcTelemetry](src/Recruitment.ServiceDefaults/Grpc/GrpcTelemetry.cs), `AddSource(Recruitment.Grpc)` в [Extensions.cs](src/Recruitment.ServiceDefaults/Extensions.cs) | один trace id через Gateway → Aggregator → 3 сервіси ([logs-grpc-trace.txt](docs/lab06/logs-grpc-trace.txt)) |
| Serilog логує gRPC і кеш зі структурованими властивостями | interceptors, [TwoLevelCache](src/Recruitment.ServiceDefaults/Caching/TwoLevelCache.cs) | §4.4, §8.2 |
| Метрики попадань у кеш у Dashboard | [CacheMetrics.cs](src/Recruitment.ServiceDefaults/Caching/CacheMetrics.cs) (`Recruitment.Cache`), `AddMeter` у ServiceDefaults | `TwoLevelCacheTests` (MetricCollector), §8.5 |
| Покращення продуктивності виміряне порівнянням HTTP і gRPC | `demo-lab06.sh bench` / `load` | §9 |
| CorrelationId у метаданих усіх gRPC-викликів | `CorrelationIdHandler` (ServiceDefaults) — gRPC-клієнти з фабрики HttpClient | `AggregatorGrpcTests` (кожен gRPC-запит), логи всіх сервісів за `[lab06-card-3]` |

---

## 14. Відповіді на контрольні питання

**1. Які переваги має gRPC над HTTP REST для комунікації між Aggregator і мікросервісами? Чому для gRPC важливий HTTP/2?**

Переваги gRPC:

* строгий контракт `.proto`, з якого генеруються і сервер, і клієнт — невідповідність типів видно під час збирання, а не в продакшні;
* компактний бінарний формат Protocol Buffers замість JSON: менше байтів і немає парсингу тексту;
* вбудовані deadline, що передаються серверу, коди статусів, метадані й trailers, retry policy каналу, streaming.

HTTP/2 — транспорт gRPC:

* **мультиплексування:** багато одночасних викликів в одному TCP/TLS-з'єднанні, кожен — окремий stream. Паралельні виклики `Task.WhenAll` не потребують пулу з'єднань і не стоять у черзі за одним запитом;
* стиснення заголовків HPACK;
* trailers після тіла — саме в них передається статус виклику (`grpc-status`) і наш `x-cache`.

Без HTTP/2 немає ні trailers, ні мультиплексування, тому gRPC вимагає HTTP/2. Тут його узгоджує ALPN на HTTPS-endpoint `Http1AndHttp2`.

**2. Коли використовувати локальне кешування, а коли розподілене? Які компроміси?**

| | Локальний кеш (`IMemoryCache`) | Розподілений кеш (Redis) |
|---|---|---|
| Швидкість | найшвидший (наносекунди, без серіалізації й мережі) | мережевий виклик і серіалізація — повільніше |
| Спільність | свій у кожного екземпляра; дублюється між репліками | спільний для всіх екземплярів |
| Після перезапуску | зникає | переживає перезапуск сервісу |
| Ризики | репліки можуть бачити різні версії даних | ще одна залежність, яка може впасти |
| Добре для | невеликих «гарячих» даних, яким можна трохи застаріти (довідники) | даних, які мають бути однаковими для всіх екземплярів, і дорогих обчислень, що варто ділити (агрегати) |

Тому тут обидва разом, а для Redis — таймаут, circuit breaker і робота без нього.

**3. Як працює дворівневе кешування і чому L1 має коротший TTL, ніж L2?**

Читання йде L1 → L2 → база. Попадання в L2 копіюється в L1, а дані з бази записуються в обидва рівні.

L1 кожного екземпляра — окрема копія. Якщо дані змінилися й L2 оновили, копії в L1 інших екземплярів залишаються старими до кінця свого TTL. Короткий TTL L1 обмежує цю застарілість кількома десятками секунд або хвилинами, а довгий TTL L2 тримає «правду» в одному місці. Якби L1 жив довше за L2, застаріла копія в пам'яті пережила б і оновлення, і закінчення запису в Redis.

Тут додатково є pub/sub-інвалідація, яка прибирає L1 одразу. TTL лишається запасним механізмом на випадок втраченого повідомлення.

**4. Що таке cache-aside і як правильно реалізувати інвалідацію при записі?**

Cache-aside: застосунок сам керує кешем. Читання — перевірити кеш; при промаху прочитати з джерела й покласти в кеш. Запис іде в базу, а кеш після нього **інвалідується** (видаляється), а не оновлюється.

Правила правильної інвалідації:

* виконувати її **синхронно** після успішного `SaveChanges` і до відповіді клієнтові — інакше наступний запит отримає старі дані;
* прибирати **всі** ключі, які містять змінені дані: картку, списки, агрегати;
* для необмежених сімейств ключів (комбінації фільтрів) використовувати ключ-версію;
* не скасовувати інвалідацію разом із запитом: дані в базі вже змінені, тому `CancellationToken.None`;
* якщо кеш недоступний, запам'ятати інвалідацію й виконати, щойно він повернеться;
* повідомити інші екземпляри (pub/sub).

**5. Як Protocol Buffers забезпечують зворотну сумісність і чому номери полів не можна змінювати?**

У бінарному повідомленні немає імен полів — лише пари «номер поля + тип кодування» → значення.

* **Сумісність:** парсер пропускає невідомі номери, зберігаючи їх як unknown fields, а відсутні поля отримують значення за замовчуванням. Тому новий сервер може додавати поля з новими номерами, і старі клієнти працюватимуть далі. Новий клієнт так само читає повідомлення старого сервера.
* **Чому номери не можна змінювати:** номер — це і є ідентичність поля. Якщо змінити його, старий клієнт не впізнає поле: значення тихо зникне (стане 0 чи ""), а може й потрапити в інше поле з тим самим номером. Помилки при цьому немає — ламаються дані (§10, перевірка 5).

Тому поле можна лише додати з новим номером або видалити, зарезервувавши номер і ім'я (`reserved 5; reserved "old_name";`).

**6. Як Task.WhenAll пришвидшує паралельні gRPC-виклики в Aggregator?**

Незалежні виклики запускаються одразу, без `await` кожного по черзі. `Task.WhenAll` чекає завершення всіх. Загальний час ≈ найдовший виклик, а не сума: у вимірюванні сума 5 викликів — 10.9 мс, а найдовший — 3.6 мс.

Потоки не блокуються: на відміну від `Task.WaitAll` чи `.Result`, асинхронне очікування нічого не тримає. gRPC-канал мультиплексує всі виклики до одного сервісу в одному HTTP/2-з'єднанні, тож паралельність не коштує нових з'єднань.

Помилки кожної гілки перехоплюються окремо (`CallAsync`), тож одна відмова не скасовує інші — звідси часткова відповідь.

**7. Як CorrelationId потрапляє в метадані gRPC-виклику без окремого коду в Aggregator?**

`AddGrpcClient` створює gRPC-канал поверх HttpClient з `IHttpClientFactory`. Отже до gRPC-клієнтів застосовуються всі обробники з `ConfigureHttpClientDefaults` у ServiceDefaults, зокрема `CorrelationIdHandler`. Він бере CorrelationId поточного вхідного запиту й додає заголовок `X-Correlation-Id` до вихідного.

Метадані gRPC і є заголовками HTTP/2, тож сервіс бачить їх як метадані виклику. На сервері той самий `CorrelationIdMiddleware` кладе значення в контекст логування.

**8. Як OpenTelemetry трасує gRPC-виклики та пов'язує spans клієнта й сервера?**

* **На клієнті** `GrpcClientInterceptor` створює span виклику (ActivitySource `Recruitment.Grpc`, атрибути `rpc.*`). Вкладений HTTP/2-запит фіксує інструментація HttpClient, і вона ж записує в заголовки `traceparent` з trace id і id поточного span.
* **На сервері** інструментація ASP.NET Core читає `traceparent` і створює серверний span як **нащадка** клієнтського — з тим самим trace id. `GrpcServerInterceptor` додає до нього `rpc.service`, `rpc.method` і `rpc.grpc.status_code`.

Так ланцюжок Gateway → Aggregator → gRPC → сервіс → SQL / MongoDB / Redis стає одним trace у Dashboard.

**9. Як правильно обрати TTL для різних типів даних у кеші?**

TTL — компроміс між навантаженням на джерело і допустимою застарілістю. Від чого він залежить:

* **Як часто змінюються дані й наскільки шкідливі застарілі дані.** Довідники — довгий TTL і absolute expiration (навички: 10 хв / 1 год). Картки сутностей, що змінюються рідко, — середній TTL плюс sliding, щоб у пам'яті лишалось лише «гаряче» (вакансія: 5 хв / 30 хв).
* **Чи є подієва інвалідація.** Якщо є, TTL — лише страховка, і його можна робити довшим.
* **Скільки варіантів ключів.** Списки з фільтрами — короткий TTL (30 с / 2 хв).
* **Чутливість.** Персональні дані — не кешувати або дуже короткий TTL.
* **Зв'язок між рівнями.** L1 завжди коротший за L2. Агрегат коротший за кеші джерел (30 с), інакше він виглядатиме «свіжішим», ніж дані, з яких його зібрано.
* **Вартість промаху.** Що дорожче джерело, то вигідніший довший TTL.

**10. Чому часткову агреговану відповідь не варто кешувати?**

Часткова відповідь — наслідок тимчасового збою одного сервісу, а не властивість даних. Якщо її закешувати, збій «застигне»: навіть коли сервіс відновиться за секунду, усі клієнти до кінця TTL отримуватимуть картку без вакансії з попередженням про недоступність.

До того ж кеш ділиться між усіма екземплярами Aggregator, тож один збій зіпсував би відповіді всім. Тому кешується лише повна відповідь, а часткова щоразу збирається заново: у [partial-catalog-down.txt](docs/lab06/partial-catalog-down.txt) повторний запит — знову `MISS`.

---

## 15. Примітки й обмеження

* **Час через gRPC — у UTC.** `google.protobuf.Timestamp` — це момент часу без часового поясу, тож дати з gRPC приходять як UTC: у JSON картки з суфіксом `Z`. Через REST сервіси віддають `DateTime` без зазначення поясу. Значення ті самі, різниться лише запис.
* **Без подій змін.** Кандидат (Hiring) і резюме (Talent) змінюються без подій для Aggregator. Картка заявки побачить ці зміни не пізніше ніж за TTL агрегату (30 с) або одразу — з `Cache-Control: no-cache`.
* **REST-ендпоінт нотаток співбесід не кешується.** `GET /api/interview-notes?...` — загальний пошук із фільтрами й пагінацією. Кешується gRPC-метод конкретної заявки, яким користується Aggregator (§9).
* **Stampede.** Одночасні промахи того самого ключа не об'єднуються (§5.4).
* **Health під час збою Redis.** Поки Redis недоступний, `/health` сервісів — Degraded. Сервіс прибирає цей стан при першій операції з кешем після паузи circuit breaker (15 с), а не одразу після запуску Redis.
