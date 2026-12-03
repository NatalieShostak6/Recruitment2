using System.Diagnostics;
using System.Reflection;
using Recruitment.Api.Caching;
using Recruitment.Api.GrpcServices;
using Recruitment.Api.Infrastructure;
using Recruitment.Bll;
using Recruitment.Bll.Services;
using Recruitment.ServiceDefaults.Caching;
using Recruitment.ServiceDefaults.Correlation;
using Recruitment.ServiceDefaults.Grpc;

var builder = WebApplication.CreateBuilder(args);

// ServiceDefaults (Лаб. 05): Serilog (структуровані логи), OpenTelemetry (трейси/метрики/логи в Dashboard,
// spans SQL-запитів Dapper/ADO.NET), health checks, service discovery, CorrelationId.
builder.AddServiceDefaults();

// BLL (а через неї — DAL: DbSession/UnitOfWork/репозиторії як Scoped). Рядок підключення:
// ConnectionStrings:HiringDb (appsettings.json) або змінна оточення ConnectionStrings__HiringDb.
builder.Services.AddBusinessLogic(builder.Configuration);

// Лаб. 06: Hiring власних даних не кешує (статуси заявок змінюються постійно, кандидати — персональні дані), але
// його дані кешує Aggregator. Після кожної зміни заявки сервіс публікує інвалідацію в Redis pub/sub
// (hiring:application:{id}, hiring:vacancy:{id}:applications) — агреговані картки зникають одразу, а не за TTL.
builder.AddTwoLevelCache();
builder.Services.Decorate<IApplicationService, ApplicationChangeNotifier>();

// Лаб. 06: gRPC-API (Protos/hiring.proto) для внутрішніх викликів — на тих самих портах, що й REST (HTTP/2 по HTTPS).
builder.AddGrpcServerDefaults();
builder.Services.AddSingleton<IGrpcExceptionMapper, HiringGrpcExceptionMapper>();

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
app.MapGrpcService<HiringGrpcService>();
app.MapGrpcReflectionInDevelopment();
app.MapDefaultEndpoints();

app.Run();

/// <summary>Потрібен для WebApplicationFactory в API-тестах.</summary>
public partial class Program;
