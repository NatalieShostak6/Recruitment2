using Microsoft.AspNetCore.Mvc;
using Yarp.ReverseProxy.Forwarder;
using Yarp.ReverseProxy.Model;

namespace Recruitment.ApiGateway;

/// <summary>
/// Крок конвеєра YARP (після load balancing, перед пересиланням):
/// <list type="bullet">
/// <item>логує РІШЕННЯ про маршрутизацію — маршрут, кластер, обраний екземпляр сервісу, метадані маршруту
/// (команда-власник, версія);</item>
/// <item>після пересилання логує помилки недоступних сервісів з деталями (connection refused, timeout …)
/// і замість порожньої 502/504 повертає клієнту ProblemDetails з correlationId.</item>
/// </list>
/// </summary>
public sealed class ProxyRoutingMiddleware(RequestDelegate next, ILogger<ProxyRoutingMiddleware> logger,
    GatewayMetrics metrics, IProblemDetailsService problemDetails)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var proxy = context.GetReverseProxyFeature();
        var route = proxy.Route.Config;
        var destination = proxy.AvailableDestinations.Count > 0
            ? proxy.AvailableDestinations[0].Model.Config.Address
            : null;

        logger.LogInformation(
            "Routing {Method} {Path} via route {RouteId} to cluster {ClusterId} at {Destination} (team {Team}, version {RouteVersion})",
            context.Request.Method, context.Request.Path.Value, route.RouteId, route.ClusterId,
            destination ?? "(no available destination)", Metadata(route.Metadata, "Team"), Metadata(route.Metadata, "Version"));

        await next(context);

        var error = context.GetForwarderErrorFeature();
        if (error is null)
        {
            return;
        }

        var target = proxy.ProxiedDestination?.Model.Config.Address ?? destination;
        logger.LogError(error.Exception,
            "Upstream {ClusterId} failed for {Method} {Path}: {ProxyError} ({Reason}); destination {Destination}, status {StatusCode}",
            route.ClusterId, context.Request.Method, context.Request.Path.Value, error.Error,
            error.Exception?.GetBaseException().Message ?? "no details", target, context.Response.StatusCode);
        metrics.RecordUpstreamError(route.RouteId, route.ClusterId ?? "-", error.Error.ToString());

        // YARP уже виставив 502/503/504, але без тіла. Пояснюємо клієнту, що сталося (без внутрішніх адрес).
        if (!context.Response.HasStarted)
        {
            await problemDetails.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = context.Response.StatusCode,
                    Title = "Upstream service is unavailable",
                    Detail = $"Service '{route.ClusterId}' could not handle the request ({error.Error}).",
                },
            });
        }
    }

    private static string Metadata(IReadOnlyDictionary<string, string>? metadata, string key) =>
        metadata is not null && metadata.TryGetValue(key, out var value) ? value : "-";
}
