using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Http.Resilience;
using Recruitment.Aggregator.Aggregation;
using Recruitment.Aggregator.Clients;
using Recruitment.ServiceDefaults.Correlation;

var builder = WebApplication.CreateBuilder(args);

// Логування, трасування, health checks, service discovery, resilience і CorrelationIdHandler для всіх HttpClient.
builder.AddServiceDefaults();

// Typed HttpClients: адреса — ЛОГІЧНЕ ім'я ресурсу AppHost, а не localhost:port.
// "https+http" — HTTPS, якщо сервіс його має, інакше HTTP; реальну адресу підставляє service discovery.
builder.Services.AddHttpClient<HiringClient>(client => client.BaseAddress = new("https+http://recruitment-api"));
builder.Services.AddHttpClient<CatalogClient>(client => client.BaseAddress = new("https+http://vacancy-catalog-api"));
builder.Services.AddHttpClient<TalentProfilesClient>(client => client.BaseAddress = new("https+http://talent-profiles-api"));

// Агрегатор має відповісти швидко й тоді, коли сервіс лежить: коротший таймаут спроби й один швидкий повтор
// замість типових трьох з експоненційною паузою. Зупинений в Aspire сервіс не відмовляє в з'єднанні (проксі Aspire
// приймає його й чекає), тож недоступність проявляється як timeout — без цих значень часткова відповідь
// чекала б десятки секунд (детальніше про resilience — Лаб. 07).
builder.Services.ConfigureAll<HttpStandardResilienceOptions>(options =>
{
    options.Retry.MaxRetryAttempts = 1;
    options.Retry.Delay = TimeSpan.FromMilliseconds(200);
    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
    options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(5);
});

builder.Services.AddScoped<RecruitmentAggregator>();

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
