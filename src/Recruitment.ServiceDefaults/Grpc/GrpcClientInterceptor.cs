using System.Diagnostics;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Logging;

namespace Recruitment.ServiceDefaults.Grpc;

/// <summary>
/// Клієнтський interceptor gRPC (Aggregator): на кожен унарний виклик — span <c>catalog.CatalogService/GetVacancy</c>
/// з атрибутами <c>rpc.*</c> і статусом, метрика <c>rpc.client.duration</c>, Debug-лог.
/// <para>
/// Ієрархія в trace: span виклику → HTTP/2-запит HttpClient (AddHttpClientInstrumentation) → серверний span сервісу.
/// Заголовок traceparent і X-Correlation-Id додають обробники HttpClient (OpenTelemetry і CorrelationIdHandler) —
/// gRPC-клієнти створюються тією самою фабрикою HttpClient, тож для них нічого окремо робити не треба.
/// </para>
/// </summary>
public sealed class GrpcClientInterceptor(GrpcTelemetry telemetry, ILogger<GrpcClientInterceptor> logger) : Interceptor
{
    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context, AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        var method = GrpcMethodName.Parse(context.Method.FullName);
        var parent = Activity.Current;
        var activity = GrpcTelemetry.ActivitySource.StartActivity(method.ToString(), ActivityKind.Internal);
        GrpcTelemetry.Tag(activity, method);
        var stopwatch = Stopwatch.StartNew();

        AsyncUnaryCall<TResponse> call;
        try
        {
            // HttpClient-запит стартує всередині continuation і успадковує наш span як батьківський.
            call = continuation(request, context);
        }
        finally
        {
            // Метод синхронний: повертаємо викликачеві його Activity.Current, інакше паралельні виклики
            // Aggregator ставали б «нащадками» один одного.
            Activity.Current = parent;
        }

        return new AsyncUnaryCall<TResponse>(
            CompleteAsync(call.ResponseAsync, method, context.Options.Deadline, activity, stopwatch),
            call.ResponseHeadersAsync,
            call.GetStatus,
            call.GetTrailers,
            call.Dispose);
    }

    private async Task<TResponse> CompleteAsync<TResponse>(Task<TResponse> response, GrpcMethodName method, DateTime? deadline,
        Activity? activity, Stopwatch stopwatch)
    {
        var status = StatusCode.OK;
        try
        {
            return await response;
        }
        catch (RpcException exception)
        {
            status = exception.StatusCode;
            throw;
        }
        catch (OperationCanceledException)
        {
            // Канал з ThrowOperationCanceledOnCancellation: і скасування, і вичерпаний deadline приходять так.
            status = deadline is { } due && due <= DateTime.UtcNow ? StatusCode.DeadlineExceeded : StatusCode.Cancelled;
            throw;
        }
        finally
        {
            var elapsedMs = stopwatch.Elapsed.TotalMilliseconds;
            GrpcTelemetry.TagStatus(activity, status);
            telemetry.RecordClient(method, status, elapsedMs);
            activity?.Dispose();
            logger.LogDebug("gRPC call {GrpcService}/{GrpcMethod} -> {GrpcStatus} in {ElapsedMs} ms",
                method.Service, method.Method, status, Math.Round(elapsedMs, 1));
        }
    }
}
