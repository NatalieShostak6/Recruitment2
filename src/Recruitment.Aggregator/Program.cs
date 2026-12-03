using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Serialization;
using Recruitment.Aggregator.Aggregation;
using Recruitment.Aggregator.Clients;
using Recruitment.ServiceDefaults.Caching;
using Recruitment.ServiceDefaults.Correlation;

var builder = WebApplication.CreateBuilder(args);

// Логування, трасування, health checks, service discovery, resilience і CorrelationIdHandler для всіх HttpClient.
builder.AddServiceDefaults();

// Лаб. 06: Redis (L2) — кеш зібраних відповідей і підписка на події змін сервісів (pub/sub).
builder.AddTwoLevelCache();

// Джерела даних: gRPC-клієнти (Лаб. 06, за замовчуванням) і REST-клієнти (Лаб. 05) — адреса кожного з них — ЛОГІЧНЕ
// ім'я ресурсу AppHost, реальну підставляє service discovery. Див. UpstreamRegistration.
builder.AddUpstreamSources();

builder.Services.AddScoped<RecruitmentAggregator>();
builder.Services.Configure<AggregatedCacheOptions>(builder.Configuration.GetSection(AggregatedCacheOptions.SectionName));
builder.Services.AddScoped<CachedRecruitmentAggregator>();
// Singleton: шина інвалідації викликає слухачів поза запитом (з кореневого контейнера).
builder.Services.AddSingleton<ICacheInvalidationListener, AggregatedResponseInvalidation>();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
        // camelCase — типово; null не серіалізуємо: секції, яку не вдалося завантажити, просто немає.
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);

builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions.TryAdd("traceId", Activity.Current?.Id ?? context.HttpContext.TraceIdentifier);
    if (CorrelationIdMiddleware.Get(context.HttpContext) is { } correlationId)
    {
        context.ProblemDetails.Extensions.TryAdd("correlationId", correlationId);
    }
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "Recruitment — Aggregator",
        Version = "v1",
        Description = "Aggregator Pattern: картка заявки й воронка вакансії з даних recruitment-api, " +
                      "vacancy-catalog-api і talent-profiles-api (паралельні виклики, часткові відповіді).",
    });

    var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xml))
    {
        options.IncludeXmlComments(xml);
    }
});

var app = builder.Build();

app.UseCorrelationId();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.DocumentTitle = "Recruitment — Aggregator");
}

app.MapControllers();
app.MapDefaultEndpoints();

app.Run();
