using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Serialization;
using Recruitment.ServiceDefaults.Correlation;
using Recruitment.ServiceDefaults.Grpc;
using VacancyCatalog.Api.Caching;
using VacancyCatalog.Api.GrpcServices;
using VacancyCatalog.Api.Infrastructure;
using VacancyCatalog.Bll;

var builder = WebApplication.CreateBuilder(args);

// ServiceDefaults (Лаб. 05): Serilog з єдиними enrichers і sinks (власна конфігурація Serilog з Лаб. 03 перенесена
// туди; розділ "Serilog" appsettings лишився лише для точкових рівнів і File sink), OpenTelemetry (spans EF Core
// через SqlClient), health checks, service discovery, CorrelationId.
builder.AddServiceDefaults();

// BLL (а через неї — DAL: CatalogDbContext, Unit of Work, ініціалізатор бази). Рядок підключення:
// ConnectionStrings:VacancyCatalogDb або змінна оточення ConnectionStrings__VacancyCatalogDb (так його передає Aspire).
builder.Services.AddBusinessLogic(builder.Configuration);

// Лаб. 06: кеш L1 (пам'ять) → L2 (Redis "redis" з AppHost) → база. Декоратори над IVacancyService / ISkillService /
// ICompanyService: картки вакансій, сторінки стрічки й довідник навичок читаються з кешу, записи інвалідують його.
// Без Redis (локальний запуск без AppHost) L2 — у пам'яті процесу; Redis, що впав, — сервіс працює з L1 і базою.
builder.AddCatalogCaching();

// Лаб. 06: gRPC-API (Protos/catalog.proto) для внутрішніх викликів — на тих самих портах, що й REST (HTTP/2 по HTTPS).
builder.AddGrpcServerDefaults();
builder.Services.AddSingleton<IGrpcExceptionMapper, CatalogGrpcExceptionMapper>();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
        // Enum у JSON — рядками ("Remote", а не 2); числа відхиляються як некоректні дані.
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));

// Помилки → ProblemDetails (RFC 9457) з traceId і correlationId — і для винятків, і для 400 валідації.
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions.TryAdd("traceId",
            Activity.Current?.Id ?? context.HttpContext.TraceIdentifier);

        var correlationId = CorrelationIdMiddleware.Get(context.HttpContext);
        if (correlationId is not null)
        {
            context.ProblemDetails.Extensions.TryAdd("correlationId", correlationId);
        }
    };
});
builder.Services.AddExceptionHandler<ExceptionToProblemDetailsHandler>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "Recruitment — Vacancy Catalog API",
        Version = "v1",
        Description = "Мікросервіс контексту Vacancy Catalog (VacancyCatalogDb, Проєкт №2): компанії, відділи, " +
                      "навички, вакансії. EF Core Code-First, Repository + Unit of Work, специфікації, " +
                      "пагінація/фільтрація/сортування в SQL."
    });

    foreach (var assembly in new[] { Assembly.GetExecutingAssembly(), typeof(DependencyInjection).Assembly })
    {
        var xml = Path.Combine(AppContext.BaseDirectory, $"{assembly.GetName().Name}.xml");
        if (File.Exists(xml))
        {
            options.IncludeXmlComments(xml);
        }
    }
});

var app = builder.Build();

// Порядок важливий: кореляція — найзовнішня, тож CorrelationId/UserId/RequestPath є в усіх записах,
// включно з межами запиту («Request started/finished»), які тепер логує middleware з ServiceDefaults.
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages(); // 404/405 без тіла теж повертаються як ProblemDetails

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.DocumentTitle = "Recruitment — Vacancy Catalog API");
}

app.UseHttpsRedirection();
app.MapControllers();
app.MapGrpcService<CatalogGrpcService>();
app.MapGrpcReflectionInDevelopment();
app.MapDefaultEndpoints();

// Міграції й сідінг виконує DatabaseInitializer (IHostedService з DAL) ще до прийому запитів —
// залежно від Database:ApplyMigrations / Database:Seed.
app.Run();

/// <summary>Потрібен для WebApplicationFactory в API-тестах.</summary>
public partial class Program;
