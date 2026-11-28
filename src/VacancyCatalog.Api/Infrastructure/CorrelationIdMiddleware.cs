using System.Diagnostics;
using System.Text.RegularExpressions;
using Serilog.Context;

namespace VacancyCatalog.Api.Infrastructure;

/// <summary>
/// Кореляційний ідентифікатор запиту: береться з заголовка X-Correlation-ID (якщо він безпечний)
/// або генерується з TraceId. Повертається у відповіді, потрапляє в ProblemDetails і — як структуровані
/// властивості Serilog (CorrelationId, UserId, RequestPath) — у КОЖЕН запис логу в межах запиту.
/// </summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-ID";
    private const string ItemKey = "CorrelationId";

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();

        // Не довіряємо довільному вводу в логах (log injection): лише короткі безпечні значення.
        var correlationId = SafeValue().IsMatch(incoming)
            ? incoming
            : Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;

        context.Items[ItemKey] = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        using (LogContext.PushProperty("CorrelationId", correlationId))
        using (LogContext.PushProperty("UserId", context.User.Identity?.Name ?? "anonymous"))
        using (LogContext.PushProperty("RequestPath", context.Request.Path.Value))
        {
            await next(context);
        }
    }

    public static string? Get(HttpContext context) => context.Items[ItemKey] as string;

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex SafeValue();
}
