using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Serilog.Context;

namespace Recruitment.ServiceDefaults.Correlation;

/// <summary>
/// Наскрізний ідентифікатор звернення (CorrelationId) — один на весь ланцюжок викликів
/// Gateway → Aggregator → мікросервіси.
/// <list type="bullet">
/// <item>Береться з заголовка <c>X-Correlation-Id</c>; якщо його немає (або значення небезпечне для логів) —
/// генерується новий GUID і записується назад у <c>Request.Headers</c>: далі його бачать YARP (копіює заголовки
/// в проксований запит) і <see cref="CorrelationIdHandler"/> (додає у вихідні запити HttpClient).</item>
/// <item>Потрапляє в <see cref="LogContext"/> — отже, в УСІ записи Serilog у межах запиту, і в тег span-а.</item>
/// <item>Повертається клієнту в заголовку відповіді.</item>
/// <item>Межі запиту логуються (boundary logging): «Request started» / «Request finished».</item>
/// </list>
/// CorrelationId ≠ TraceId: перший створює й передає сам застосунок (бізнес-ідентифікатор звернення, його можна
/// назвати підтримці), другий генерує OpenTelemetry для технічного трасування.
/// </summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";
    public const string LogPropertyName = "CorrelationId";
    public const string ActivityTagName = "correlation.id";
    private const string ItemKey = "CorrelationId";

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();

        // Не довіряємо довільному вводу в логах (log injection): лише короткі безпечні значення.
        var accepted = SafeValue().IsMatch(incoming);
        var correlationId = accepted ? incoming : Guid.NewGuid().ToString();
        if (!accepted)
        {
            context.Request.Headers[HeaderName] = correlationId; // далі його побачать YARP і HttpClient
        }

        context.Items[ItemKey] = correlationId;
        Activity.Current?.SetTag(ActivityTagName, correlationId);

        // Заголовок відповіді ставимо в останній момент: YARP копіює заголовки відповіді сервісу (там той самий
        // X-Correlation-Id) — значення має бути одне, а не «id, id».
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(LogPropertyName, correlationId))
        using (LogContext.PushProperty("UserId", context.User.Identity?.Name ?? "anonymous"))
        using (LogContext.PushProperty("RequestPath", context.Request.Path.Value))
        {
            // Health checks Aspire опитує кожні кілька секунд — їх межі не логуємо, щоб не засмічувати логи.
            if (IsInfrastructureProbe(context.Request.Path))
            {
                await next(context);
                return;
            }

            if (!accepted)
            {
                if (string.IsNullOrEmpty(incoming))
                {
                    logger.LogInformation("Generated new CorrelationId for {Method} {Path}",
                        context.Request.Method, context.Request.Path.Value);
                }
                else
                {
                    // Саме значення не логуємо — воно небезпечне.
                    logger.LogWarning("Rejected unsafe {Header} header ({Length} chars); generated a new CorrelationId",
                        HeaderName, incoming.Length);
                }
            }

            logger.LogInformation("Request started {Method} {Path}{QueryString} from {ClientIp}",
                context.Request.Method, context.Request.Path.Value, context.Request.QueryString.Value,
                context.Connection.RemoteIpAddress?.ToString());

            var stopwatch = Stopwatch.StartNew();
            try
            {
                await next(context);
            }
            finally
            {
                logger.LogInformation("Request finished {Method} {Path} with {StatusCode} in {ElapsedMs} ms",
                    context.Request.Method, context.Request.Path.Value, context.Response.StatusCode,
                    stopwatch.ElapsedMilliseconds);
            }
        }
    }

    /// <summary>CorrelationId поточного запиту (для ProblemDetails, вихідних викликів тощо).</summary>
    public static string? Get(HttpContext context) =>
        context.Items[ItemKey] as string
        ?? (context.Request.Headers.TryGetValue(HeaderName, out var value) ? value.ToString() : null);

    private static bool IsInfrastructureProbe(PathString path) =>
        path.StartsWithSegments(Microsoft.Extensions.Hosting.Extensions.HealthEndpointPath)
        || path.StartsWithSegments(Microsoft.Extensions.Hosting.Extensions.AlivenessEndpointPath);

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex SafeValue();
}
