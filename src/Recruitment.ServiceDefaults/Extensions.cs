using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Recruitment.ServiceDefaults.Caching;
using Recruitment.ServiceDefaults.Correlation;
using Recruitment.ServiceDefaults.Grpc;
using Recruitment.ServiceDefaults.Logging;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// ServiceDefaults — спільні наскрізні налаштування, які підключає КОЖЕН сервіс платформи (три мікросервіси з
/// Лаб. 02–04, Gateway, Aggregator) одним викликом <see cref="AddServiceDefaults{TBuilder}"/>:
/// Serilog (структуровані логи), OpenTelemetry (трасування/метрики/логи → Aspire Dashboard), health checks,
/// service discovery, resilience і CorrelationId для HttpClient.
/// </summary>
public static class Extensions
{
    internal const string HealthEndpointPath = "/health";
    internal const string AlivenessEndpointPath = "/alive";

    /// <summary>ActivitySource, який підтримує драйвер MongoDB 3.x (вбудована OpenTelemetry-інструментація).</summary>
    public const string MongoDbActivitySource = "MongoDB.Driver";

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.AddSerilogLogging();

        builder.ConfigureOpenTelemetry();

        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();

        // CorrelationIdHandler читає CorrelationId вхідного запиту з HttpContext.
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddTransient<CorrelationIdHandler>();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            // Retry, timeout, circuit breaker (детально — Лаб. 07).
            http.AddStandardResilienceHandler();

            // http://orders-api → реальна адреса, яку передав Aspire (services__orders-api__http__0).
            http.AddServiceDiscovery();

            // Той самий X-Correlation-Id у кожному вихідному запиті.
            http.AddHttpMessageHandler<CorrelationIdHandler>();
        });

        return builder;
    }

    /// <summary>Ім'я сервісу в логах і телеметрії: Aspire передає ім'я ресурсу в OTEL_SERVICE_NAME.</summary>
    public static string GetServiceName(this IHostApplicationBuilder builder) =>
        builder.Configuration["OTEL_SERVICE_NAME"] is { Length: > 0 } name ? name : builder.Environment.ApplicationName;

    /// <summary>
    /// Serilog — основний провайдер логування. Кожен запис — об'єкт з окремими полями (ServiceName, Environment,
    /// MachineName, ThreadId, CorrelationId, TraceId, SpanId + властивості шаблону повідомлення).
    /// </summary>
    public static TBuilder AddSerilogLogging<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        var serviceName = builder.GetServiceName();
        var environment = builder.Environment.EnvironmentName;
        var minimumLevel = builder.Environment.IsDevelopment() ? LogEventLevel.Debug : LogEventLevel.Information;

        // Типовий рівень — і в конфігурації: якщо в розділі "Serilog:MinimumLevel" є лише Override (без Default),
        // ReadFrom.Configuration інакше трактує порожнє значення самого розділу як рівень і падає.
        // Сервіс (або змінна оточення Serilog__MinimumLevel__Default) усе ще може задати власний рівень.
        if (string.IsNullOrWhiteSpace(builder.Configuration["Serilog:MinimumLevel:Default"]))
        {
            builder.Configuration["Serilog:MinimumLevel:Default"] = minimumLevel.ToString();
        }

        // Стандартні провайдери (Console, Debug, EventLog) дублювали б вивід Serilog. Лишається тільки
        // провайдер OpenTelemetry (ConfigureOpenTelemetry), якому Serilog передає записи (writeToProviders).
        builder.Logging.ClearProviders();

        builder.Services.AddSerilog((services, logger) => logger
                .MinimumLevel.Is(minimumLevel)
                // Шумна інфраструктура — лише попередження; власний код сервісів — Debug у Development.
                .MinimumLevel.Override("Microsoft", LogEventLevel.Information)
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .MinimumLevel.Override("System", LogEventLevel.Warning)
                .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
                .MinimumLevel.Override("Polly", LogEventLevel.Warning)
                .MinimumLevel.Override("MongoDB", LogEventLevel.Warning)
                .MinimumLevel.Override("Yarp", LogEventLevel.Information)
                .MinimumLevel.Override("Grpc", LogEventLevel.Information)        // внутрішні Debug-логи gRPC (читання/запис кожного повідомлення)
                .MinimumLevel.Override("StackExchange.Redis", LogEventLevel.Warning)
                // Розділ "Serilog" з appsettings сервісу (якщо є) — точкові рівні й додаткові sinks (наприклад, File).
                .ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()                       // CorrelationId, UserId, RequestPath з middleware
                .Enrich.WithProperty("ServiceName", serviceName)
                .Enrich.WithProperty("Environment", environment)
                .Enrich.WithMachineName()
                .Enrich.WithThreadId()
                .Enrich.With<ActivityEnricher>()               // TraceId, SpanId
                .WriteTo.Console(new CompactJsonFormatter()),  // JSON у вкладці Console logs Dashboard
            // → провайдер OpenTelemetry → OTLP → вкладка Structured logs Dashboard (з усіма властивостями).
            writeToProviders: true);

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        // Sampling: 100 % у Development, у Production — відсоток з конфігурації (Telemetry:SamplingRatio, типово 20 %).
        // ParentBased: рішення приймає перший сервіс ланцюжка (Gateway), решта його успадковує — trace не рветься.
        var samplingRatio = builder.Environment.IsDevelopment()
            ? 1.0
            : builder.Configuration.GetValue("Telemetry:SamplingRatio", 0.2);

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddAttributes(
            [
                new("deployment.environment.name", builder.Environment.EnvironmentName),
            ]))
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter(builder.Environment.ApplicationName) // власні метрики сервісу (наприклад, Gateway)
                    .AddMeter(CacheMetrics.MeterName)              // cache.hits, cache.misses, cache.hit_ratio… (Лаб. 06)
                    .AddMeter(GrpcTelemetry.MeterName);            // rpc.server.duration, rpc.client.duration (Лаб. 06)
            })
            .WithTracing(tracing =>
            {
                tracing.SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(samplingRatio)))
                    .AddSource(builder.Environment.ApplicationName) // власні spans через ActivitySource
                    .AddSource(GrpcTelemetry.ActivitySourceName)    // клієнтські spans gRPC-викликів (Лаб. 06)
                    .AddSource(MongoDbActivitySource)               // команди MongoDB (Лаб. 04)
                    .AddAspNetCoreInstrumentation(tracing =>
                        // Exclude health check requests from tracing
                        tracing.Filter = context =>
                            !context.Request.Path.StartsWithSegments(HealthEndpointPath)
                            && !context.Request.Path.StartsWithSegments(AlivenessEndpointPath)
                    )
                    // Клієнтські gRPC-виклики йдуть через HttpClient — їх фіксує ця ж інструментація (HTTP/2 POST
                    // /catalog.CatalogService/GetVacancy); серверні — інструментація ASP.NET Core (атрибути rpc.* додає
                    // GrpcServerInterceptor). Spans клієнта й сервера пов'язує заголовок traceparent.
                    .AddHttpClientInstrumentation()
                    // Microsoft.Data.SqlClient: і Dapper/ADO.NET (Лаб. 02), і EF Core (Лаб. 03).
                    .AddSqlClientInstrumentation();
            });

        builder.AddOpenTelemetryExporters();

        return builder;
    }

    private static TBuilder AddOpenTelemetryExporters<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        // Адресу OTLP-приймача Dashboard передає Aspire; експорт батчевий — не блокує обробку запитів.
        var useOtlpExporter = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

        if (useOtlpExporter)
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        return builder;
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            // Add a default liveness check to ensure app is responsive
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        return builder;
    }

    /// <summary>
    /// CorrelationId: прийняти/згенерувати, покласти в LogContext і заголовок відповіді, залогувати межі запиту.
    /// Реєструється одразу після <c>builder.Build()</c> — найзовнішнім (у Gateway — до MapReverseProxy).
    /// </summary>
    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) =>
        app.UseMiddleware<CorrelationIdMiddleware>();

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        // Adding health checks endpoints to applications in non-development environments has security implications.
        // See https://aka.ms/aspire/healthchecks for details before enabling these endpoints in non-development environments.
        if (app.Environment.IsDevelopment())
        {
            // All health checks must pass for app to be considered ready to accept traffic after starting.
            // Відповідь — JSON з усіма перевірками та їх даними (зокрема статистикою кешу, Лаб. 06); HTTP-статус той
            // самий, що й типово: Healthy/Degraded → 200, Unhealthy → 503.
            app.MapHealthChecks(HealthEndpointPath, new HealthCheckOptions { ResponseWriter = WriteHealthJsonAsync });

            // Only health checks tagged with the "live" tag must pass for app to be considered alive
            app.MapHealthChecks(AlivenessEndpointPath, new HealthCheckOptions
            {
                Predicate = r => r.Tags.Contains("live")
            });
        }

        return app;
    }

    private static Task WriteHealthJsonAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        return context.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                description = entry.Value.Description,
                durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 1),
                data = entry.Value.Data.Count == 0 ? null : entry.Value.Data,
            }),
        }, HealthJson));
    }

    private static readonly JsonSerializerOptions HealthJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };
}
