using Microsoft.AspNetCore.Http;

namespace Recruitment.ServiceDefaults.Caching;

/// <summary>
/// Звідки прийшла відповідь кешу в межах поточного запиту — для клієнта:
/// REST-відповідь отримує заголовок <c>X-Cache: vacancy=HIT-L1</c>, gRPC-відповідь — trailer <c>x-cache</c>
/// (додає <see cref="Grpc.GrpcServerInterceptor"/>). Так само визначається транспорт (http/grpc), щоб попадання для gRPC
/// і для HTTP логувались і рахувались окремо.
/// </summary>
public sealed class CacheOutcomeTracker(IHttpContextAccessor accessor)
{
    public const string HeaderName = "X-Cache";
    private const string ItemKey = "Recruitment.Cache.Outcomes";

    /// <summary>http, grpc або background (прогрівання кешу, фонові задачі — поза HTTP-запитом).</summary>
    public string Transport => accessor.HttpContext is { } context ? TransportOf(context) : "background";

    public void Record(string entry, string outcome)
    {
        if (accessor.HttpContext is not { } context)
        {
            return;
        }

        if (context.Items[ItemKey] is not List<string> outcomes)
        {
            outcomes = [];
            context.Items[ItemKey] = outcomes;
            if (!IsGrpc(context) && !context.Response.HasStarted)
            {
                context.Response.OnStarting(() =>
                {
                    lock (outcomes)
                    {
                        context.Response.Headers[HeaderName] = string.Join(", ", outcomes);
                    }

                    return Task.CompletedTask;
                });
            }
        }

        lock (outcomes)
        {
            outcomes.Add($"{entry}={outcome}");
        }
    }

    /// <summary>Усі результати пошуку в кеші за запит, наприклад <c>vacancy=HIT-L2</c>, або <c>null</c>.</summary>
    public static string? Get(HttpContext? context)
    {
        if (context?.Items[ItemKey] is not List<string> outcomes)
        {
            return null;
        }

        lock (outcomes)
        {
            return string.Join(", ", outcomes);
        }
    }

    public static bool IsGrpc(HttpContext context) =>
        context.Request.ContentType?.StartsWith("application/grpc", StringComparison.OrdinalIgnoreCase) == true;

    private static string TransportOf(HttpContext context) => IsGrpc(context) ? "grpc" : "http";
}
