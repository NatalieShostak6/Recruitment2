using Microsoft.AspNetCore.Http;

namespace Recruitment.ServiceDefaults.Correlation;

/// <summary>
/// Додає CorrelationId поточного вхідного запиту у ВИХІДНІ HTTP-запити до інших сервісів. Підключений до всіх
/// HttpClient через <c>ConfigureHttpClientDefaults</c> у ServiceDefaults — typed-клієнтам Aggregator нічого робити
/// не потрібно. (TraceId/traceparent передає інструментація OpenTelemetry окремо.)
/// </summary>
public sealed class CorrelationIdHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var correlationId = accessor.HttpContext is { } context ? CorrelationIdMiddleware.Get(context) : null;

        // Contains: resilience-handler може надіслати той самий HttpRequestMessage повторно (retry).
        if (!string.IsNullOrEmpty(correlationId) && !request.Headers.Contains(CorrelationIdMiddleware.HeaderName))
        {
            request.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, correlationId);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
