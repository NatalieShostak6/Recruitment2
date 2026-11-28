using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Recruitment.ApiGateway;

/// <summary>
/// Власні метрики шлюзу (вкладка Metrics в Aspire Dashboard, meter <see cref="MeterName"/>):
/// <list type="bullet">
/// <item><c>gateway.requests</c> — кількість запитів (requests/sec — швидкість зростання лічильника);</item>
/// <item><c>gateway.request.duration</c> — гістограма тривалості (середній час, перцентилі);</item>
/// <item><c>gateway.upstream.errors</c> — помилки недоступних сервісів (частка помилок = errors / requests).</item>
/// </list>
/// Теги: маршрут, кластер, код статусу — можна фільтрувати по кожному сервісу.
/// </summary>
public sealed class GatewayMetrics
{
    /// <summary>Збігається з ім'ям застосунку — ServiceDefaults підключає meter з таким іменем до OpenTelemetry.</summary>
    public const string MeterName = "Recruitment.ApiGateway";

    private readonly Counter<long> _requests;
    private readonly Histogram<double> _duration;
    private readonly Counter<long> _upstreamErrors;

    public GatewayMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _requests = meter.CreateCounter<long>("gateway.requests", "{request}", "Requests handled by the API gateway");
        _duration = meter.CreateHistogram<double>("gateway.request.duration", "ms", "End-to-end gateway request duration");
        _upstreamErrors = meter.CreateCounter<long>("gateway.upstream.errors", "{error}",
            "Failed calls to upstream services (timeout, connection refused, ...)");
    }

    public void RecordRequest(string route, string cluster, int statusCode, double elapsedMs)
    {
        var tags = new TagList
        {
            { "gateway.route", route },
            { "gateway.cluster", cluster },
            { "http.response.status_code", statusCode },
        };
        _requests.Add(1, tags);
        _duration.Record(elapsedMs, tags);
    }

    public void RecordUpstreamError(string route, string cluster, string error) =>
        _upstreamErrors.Add(1, new TagList
        {
            { "gateway.route", route },
            { "gateway.cluster", cluster },
            { "gateway.error", error },
        });
}
