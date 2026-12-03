using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MediatR;
using Recruitment.ServiceDefaults.Correlation;
using Recruitment.ServiceDefaults.Grpc;
using TalentProfiles.Application;
using TalentProfiles.Application.Common.Mappings;
using TalentProfiles.Infrastructure;
using TalentProfiles.Infrastructure.Persistence;
using TalentProfiles.WebApi.Caching;
using TalentProfiles.WebApi.ErrorHandling;
using TalentProfiles.WebApi.GrpcServices;

var builder = WebApplication.CreateBuilder(args);

// ServiceDefaults (Лаб. 05): Serilog з єдиними enrichers і sinks (власна конфігурація Serilog з Лаб. 04 перенесена
// туди), OpenTelemetry (spans команд MongoDB — вбудована інструментація драйвера 3.x), health checks,
// service discovery, CorrelationId.
builder.AddServiceDefaults();

// ШАРИ. Кожен шар реєструє себе сам; WebApi знає про Infrastructure лише заради цього виклику.
builder.Services
    .AddApplication(builder.Configuration)      // MediatR: обробники + behaviors, валідатори FluentValidation
    .AddInfrastructure(builder.Configuration);  // MongoDB: мапінг, контекст, репозиторії, запити, індекси, сідінг

// Лаб. 06: дворівневий кеш (L1 пам'ять → L2 Redis "redis" з AppHost). Behavior реєструється ПІСЛЯ AddApplication —
// тобто найближчим до обробника, після валідації: кешується статистика співбесід, команди над нотатками її
// інвалідують. Application про кеш не знає (правило залежностей Clean Architecture).
builder.AddTwoLevelCache();
builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(InterviewNotesCacheBehavior<,>));

// Лаб. 06: gRPC-API (Protos/talent.proto) для внутрішніх викликів — на тих самих портах, що й REST (HTTP/2 по HTTPS).
builder.AddGrpcServerDefaults();
builder.Services.AddSingleton<IGrpcExceptionMapper, TalentGrpcExceptionMapper>();

// AutoMapper: профілі Application (сутність → DTO) і WebApi (тіло запиту → команда).
builder.Services.AddAutoMapper(cfg =>
{
    var licenseKey = builder.Configuration["LuckyPenny:LicenseKey"];
    if (!string.IsNullOrWhiteSpace(licenseKey))
    {
        cfg.LicenseKey = licenseKey;
    }

    cfg.AddMaps(typeof(MappingProfile).Assembly, typeof(Program).Assembly);
});

builder.Services.AddControllers(options =>
        // Обов'язковість полів перевіряє FluentValidation у pipeline MediatR — одне джерело правил і один формат 400.
        options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true)
    .AddJsonOptions(options =>
        // Enum у JSON — рядками ("Technical", а не 1), як і в документах MongoDB.
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));

// Помилки → ProblemDetails (RFC 9457) з traceId і correlationId.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions.TryAdd("traceId", Activity.Current?.Id ?? context.HttpContext.TraceIdentifier);
    var correlationId = CorrelationIdMiddleware.Get(context.HttpContext);
    if (correlationId is not null)
    {
        context.ProblemDetails.Extensions.TryAdd("correlationId", correlationId);
    }
});
builder.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();

// Health check MongoDB (ping) — доступний на /health разом із перевірками ServiceDefaults.
builder.Services.AddHealthChecks().AddMongoDb(
    clientFactory: sp => sp.GetRequiredService<IMongoClient>(),
    databaseNameFactory: sp => sp.GetRequiredService<IOptions<MongoDbOptions>>().Value.DatabaseName,
    name: "mongodb",
    tags: ["ready"],
    timeout: TimeSpan.FromSeconds(3));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "Recruitment — Talent Profiles API",
        Version = "v1",
        Description = "Мікросервіс контексту Talent Profiles (MongoDB talent_profiles, Проєкт №3): резюме кандидатів " +
                      "і нотатки співбесід. Clean Architecture, CQRS + MediatR, валідація в pipeline behaviors, " +
                      "оптимістична конкурентність через ETag / If-Match."
    });

    foreach (var assembly in new[] { Assembly.GetExecutingAssembly(), typeof(MappingProfile).Assembly })
    {
        var xml = Path.Combine(AppContext.BaseDirectory, $"{assembly.GetName().Name}.xml");
        if (File.Exists(xml))
        {
            options.IncludeXmlComments(xml);
        }
    }
});

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>(); // з ServiceDefaults; межі запиту логує він
app.UseExceptionHandler();
app.UseStatusCodePages(); // 404/405 без тіла теж повертаються як ProblemDetails

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.DocumentTitle = "Recruitment — Talent Profiles API");
}

app.UseHttpsRedirection();
app.MapControllers();
app.MapGrpcService<TalentGrpcService>();
app.MapGrpcReflectionInDevelopment();
app.MapDefaultEndpoints();

// До прийому запитів IndexCreationService і DataSeedingService (IHostedService з Infrastructure)
// створюють колекції, індекси й seed-дані.
app.Run();

/// <summary>Потрібен для WebApplicationFactory в API-тестах.</summary>
public partial class Program;
