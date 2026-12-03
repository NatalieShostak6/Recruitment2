using System.Diagnostics;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Logging;
using Recruitment.ServiceDefaults.Caching;

namespace Recruitment.ServiceDefaults.Grpc;

/// <summary>
/// Перетворення доменного винятку сервісу на статус gRPC (аналог глобального IExceptionHandler для REST).
/// Кожен мікросервіс реєструє власний мапер: доменні винятки в них різні.
/// </summary>
public interface IGrpcExceptionMapper
{
    /// <summary>Статус для винятку або <c>null</c>, якщо мапер його не знає.</summary>
    Status? Map(Exception exception);
}

/// <summary>
/// Серверний interceptor усіх gRPC-сервісів платформи (підключається в <c>AddGrpcServerDefaults</c>):
/// <list type="bullet">
/// <item>структурований лог кожного вхідного виклику: метод, адреса клієнта (peer), статус, тривалість;</item>
/// <item>атрибути <c>rpc.*</c> на серверному span ASP.NET Core і метрика <c>rpc.server.duration</c>;</item>
/// <item>доменні винятки → <see cref="RpcException"/> з правильним кодом (NotFound, InvalidArgument…) через
/// <see cref="IGrpcExceptionMapper"/>; невідомі → Internal без внутрішніх подробиць (stack trace — лише в лог);</item>
/// <item>ознака попадання в кеш (<c>x-cache</c>) — у trailers відповіді.</item>
/// </list>
/// </summary>
public sealed class GrpcServerInterceptor(
    ILogger<GrpcServerInterceptor> logger,
    GrpcTelemetry telemetry,
    IEnumerable<IGrpcExceptionMapper> mappers) : Interceptor
{
    public const string CacheTrailer = "x-cache";

    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(TRequest request,
        ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        var method = GrpcMethodName.Parse(context.Method);
        var activity = Activity.Current; // серверний span ASP.NET Core: POST /catalog.CatalogService/GetVacancy
        GrpcTelemetry.Tag(activity, method);
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var response = await continuation(request, context);
            AddCacheTrailer(context);
            Complete(method, context, StatusCode.OK, stopwatch, activity);
            return response;
        }
        catch (RpcException exception)
        {
            Complete(method, context, exception.StatusCode, stopwatch, activity, exception);
            throw;
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            // Клієнт скасував виклик або минув його deadline — відповідати нікому.
            Complete(method, context, StatusCode.Cancelled, stopwatch, activity);
            throw new RpcException(new Status(StatusCode.Cancelled, "The call was cancelled by the client."));
        }
        catch (Exception exception)
        {
            var status = mappers.Select(m => m.Map(exception)).FirstOrDefault(s => s is not null)
                         ?? new Status(StatusCode.Internal, "An unexpected error occurred.");
            Complete(method, context, status.StatusCode, stopwatch, activity, exception);
            throw new RpcException(status);
        }
    }

    private void Complete(GrpcMethodName method, ServerCallContext context, StatusCode status, Stopwatch stopwatch,
        Activity? activity, Exception? exception = null)
    {
        var elapsedMs = stopwatch.Elapsed.TotalMilliseconds;
        GrpcTelemetry.TagStatus(activity, status);
        telemetry.RecordServer(method, status, elapsedMs);

        const string template = "gRPC {GrpcService}/{GrpcMethod} from {Peer} -> {GrpcStatus} in {ElapsedMs} ms";
        var args = new object?[] { method.Service, method.Method, context.Peer, status, Math.Round(elapsedMs, 1) };
        switch (status)
        {
            case StatusCode.OK:
            case StatusCode.Cancelled:
                logger.LogInformation(template, args);
                break;
            case StatusCode.Internal or StatusCode.Unknown or StatusCode.DataLoss:
                logger.LogError(exception, template, args); // зі stack trace
                break;
            default:
                // Очікувані відмови (NotFound, InvalidArgument…): виняток зі stack trace — для діагностики.
                logger.LogWarning(exception, template, args);
                break;
        }
    }

    private static void AddCacheTrailer(ServerCallContext context)
    {
        if (CacheOutcomeTracker.Get(context.GetHttpContext()) is { Length: > 0 } outcomes)
        {
            context.ResponseTrailers.Add(CacheTrailer, outcomes);
        }
    }
}
