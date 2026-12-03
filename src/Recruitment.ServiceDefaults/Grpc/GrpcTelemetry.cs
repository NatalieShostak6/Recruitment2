using System.Diagnostics;
using System.Diagnostics.Metrics;
using Grpc.Core;

namespace Recruitment.ServiceDefaults.Grpc;

/// <summary>
/// Телеметрія gRPC за семантичними конвенціями OpenTelemetry для RPC: атрибути <c>rpc.system</c>,
/// <c>rpc.service</c>, <c>rpc.method</c>, <c>rpc.grpc.status_code</c> на spans і гістограми тривалості
/// <c>rpc.server.duration</c> / <c>rpc.client.duration</c> (мс) у метриках Dashboard.
/// </summary>
public sealed class GrpcTelemetry
{
    public const string MeterName = "Recruitment.Grpc";
    public const string ActivitySourceName = "Recruitment.Grpc";

    /// <summary>Клієнтські spans gRPC-викликів (створює <see cref="GrpcClientInterceptor"/>).</summary>
    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    private readonly Histogram<double> _serverDuration;
    private readonly Histogram<double> _clientDuration;

    public GrpcTelemetry(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _serverDuration = meter.CreateHistogram<double>("rpc.server.duration", "ms",
            "Duration of incoming gRPC calls (server side)");
        _clientDuration = meter.CreateHistogram<double>("rpc.client.duration", "ms",
            "Duration of outgoing gRPC calls (client side)");
    }

    public void RecordServer(GrpcMethodName method, StatusCode status, double elapsedMs) =>
        _serverDuration.Record(elapsedMs, Tags(method, status));

    public void RecordClient(GrpcMethodName method, StatusCode status, double elapsedMs) =>
        _clientDuration.Record(elapsedMs, Tags(method, status));

    /// <summary>Атрибути RPC на span (серверний span ASP.NET Core або клієнтський span interceptor-а).</summary>
    public static void Tag(Activity? activity, GrpcMethodName method)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetTag("rpc.system", "grpc");
        activity.SetTag("rpc.service", method.Service);
        activity.SetTag("rpc.method", method.Method);
    }

    public static void TagStatus(Activity? activity, StatusCode status)
    {
        activity?.SetTag("rpc.grpc.status_code", (int)status);
        if (status != StatusCode.OK)
        {
            activity?.SetStatus(ActivityStatusCode.Error, status.ToString());
        }
    }

    private static TagList Tags(GrpcMethodName method, StatusCode status) => new()
    {
        { "rpc.system", "grpc" },
        { "rpc.service", method.Service },
        { "rpc.method", method.Method },
        { "rpc.grpc.status_code", (int)status },
    };
}

/// <summary>Повне ім'я методу gRPC <c>/catalog.CatalogService/GetVacancy</c> → сервіс і метод.</summary>
public readonly record struct GrpcMethodName(string Service, string Method)
{
    public static GrpcMethodName Parse(string fullName)
    {
        var trimmed = fullName.TrimStart('/');
        var slash = trimmed.LastIndexOf('/');
        return slash < 0 ? new(trimmed, trimmed) : new(trimmed[..slash], trimmed[(slash + 1)..]);
    }

    public override string ToString() => $"{Service}/{Method}";
}
