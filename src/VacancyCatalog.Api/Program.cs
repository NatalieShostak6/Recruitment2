using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Serialization;
using Serilog;
using VacancyCatalog.Api.Infrastructure;
using VacancyCatalog.Bll;

var builder = WebApplication.CreateBuilder(args);

// ЛОГУВАННЯ — Serilog замість стандартних провайдерів. Конфігурація (рівні, sinks, властивості) —
// у розділі "Serilog" appsettings*.json, тож її можна змінити змінними оточення (Serilog__MinimumLevel__Default=...).
// ServiceDefaults додає провайдер OpenTelemetry (логи в Aspire Dashboard), а writeToProviders: true
// пересилає йому події Serilog.
builder.Logging.ClearProviders();
builder.AddServiceDefaults();
builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext(),
    writeToProviders: true);

// BLL (а через неї — DAL: CatalogDbContext, Unit of Work, ініціалізатор бази). Рядок підключення:
// ConnectionStrings:VacancyCatalogDb або змінна оточення ConnectionStrings__VacancyCatalogDb (так його передає Aspire).
builder.Services.AddBusinessLogic(builder.Configuration);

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
// включно з підсумковим записом запиту від UseSerilogRequestLogging.
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSerilogRequestLogging(options =>
    options.EnrichDiagnosticContext = (diagnostics, http) =>
        diagnostics.Set("QueryString", http.Request.QueryString.Value));
app.UseExceptionHandler();
app.UseStatusCodePages(); // 404/405 без тіла теж повертаються як ProblemDetails

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.DocumentTitle = "Recruitment — Vacancy Catalog API");
}

app.UseHttpsRedirection();
app.MapControllers();
app.MapDefaultEndpoints();

// Міграції й сідінг виконує DatabaseInitializer (IHostedService з DAL) ще до прийому запитів —
// залежно від Database:ApplyMigrations / Database:Seed.
app.Run();

/// <summary>Потрібен для WebApplicationFactory в API-тестах.</summary>
public partial class Program;
