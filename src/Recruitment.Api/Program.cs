using System.Diagnostics;
using System.Reflection;
using Recruitment.Api.Infrastructure;
using Recruitment.Bll;

var builder = WebApplication.CreateBuilder(args);

// Aspire: OpenTelemetry (логи/трейси/метрики в Dashboard), health checks, service discovery.
builder.AddServiceDefaults();

// Логування — вбудований ILogger; scope з CorrelationId потрапляє в консоль і OpenTelemetry.
builder.Logging.AddSimpleConsole(options => options.IncludeScopes = true);

// BLL (а через неї — DAL: DbSession/UnitOfWork/репозиторії як Scoped). Рядок підключення:
// ConnectionStrings:HiringDb (appsettings.json) або змінна оточення ConnectionStrings__HiringDb.
builder.Services.AddBusinessLogic(builder.Configuration);

builder.Services.AddControllers();

// Помилки -> ProblemDetails з traceId і correlationId.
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
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "Recruitment — Hiring API",
        Version = "v1",
        Description = "Мікросервіс контексту Hiring (HiringDb): кандидати, вакансії (локальна копія), " +
                      "заявки, офери та транзакційна операція «найняти». Три шари: Api → Bll → Dal (ADO.NET + Dapper)."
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

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages(); // 404/405 без тіла теж повертаються як ProblemDetails

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.DocumentTitle = "Recruitment — Hiring API");
}

app.UseHttpsRedirection();
app.MapControllers();
app.MapDefaultEndpoints();

app.Run();

/// <summary>Потрібен для WebApplicationFactory в API-тестах.</summary>
public partial class Program;
