using System.Diagnostics;
using Serilog.Core;
using Serilog.Events;

namespace Recruitment.ServiceDefaults.Logging;

/// <summary>
/// Додає до кожного запису Serilog властивості <c>TraceId</c> і <c>SpanId</c> поточного span-а OpenTelemetry —
/// так від рядка логу можна перейти до trace (і навпаки), а в Dashboard шукати логи за TraceId як за атрибутом.
/// </summary>
public sealed class ActivityEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var activity = Activity.Current;
        if (activity is null)
        {
            return;
        }

        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("TraceId", activity.TraceId.ToHexString()));
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("SpanId", activity.SpanId.ToHexString()));
    }
}
