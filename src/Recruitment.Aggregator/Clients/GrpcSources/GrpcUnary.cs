using Grpc.Core;
using Microsoft.Extensions.Options;
using Recruitment.ServiceDefaults.Grpc;

namespace Recruitment.Aggregator.Clients.GrpcSources;

/// <summary>Налаштування викликів сервісів (розділ <c>Aggregator</c>).</summary>
public sealed class UpstreamOptions
{
    public const string SectionName = "Aggregator";

    /// <summary>Транспорт за замовчуванням — gRPC (Лаб. 06); <c>Http</c> — REST-клієнти Лаб. 05.</summary>
    public UpstreamTransport Transport { get; set; } = UpstreamTransport.Grpc;

    /// <summary>
    /// Дозволити заголовок <c>X-Aggregator-Transport: http|grpc</c> на окремий запит — для порівняння швидкодії
    /// HTTP і gRPC на тих самих даних. Лише Development (appsettings.Development.json).
    /// </summary>
    public bool AllowTransportOverride { get; set; }

    /// <summary>
    /// Deadline одного gRPC-виклику, включно з повтором. Аналог таймаутів HTTP-клієнтів Лаб. 05: зупинений сервіс дає
    /// часткову відповідь за секунди, а не за хвилину. Deadline передається серверу (заголовок grpc-timeout) —
    /// сервер теж скасовує роботу, на яку вже ніхто не чекає.
    /// </summary>
    public TimeSpan GrpcDeadline { get; set; } = TimeSpan.FromSeconds(3);
}

/// <summary>
/// Один унарний gRPC-виклик джерела: deadline і скасування, NOT_FOUND → <c>null</c> (як 404 у REST), trailer
/// <c>x-cache</c> → <see cref="UpstreamCallInfo"/>. Інші статуси летять як <see cref="RpcException"/> — агрегатор
/// перетворює їх на «сервіс недоступний».
/// </summary>
public sealed class GrpcUnary(IOptions<UpstreamOptions> options)
{
    public CallOptions Options(CancellationToken cancellationToken) =>
        new(deadline: DateTime.UtcNow.Add(options.Value.GrpcDeadline), cancellationToken: cancellationToken);

    public async Task<TResponse?> CallAsync<TResponse>(Func<CallOptions, AsyncUnaryCall<TResponse>> start,
        CancellationToken cancellationToken) where TResponse : class
    {
        UpstreamCallInfo.Report("grpc", null);
        using var call = start(Options(cancellationToken));
        try
        {
            var response = await call.ResponseAsync;
            UpstreamCallInfo.Report("grpc", call.GetTrailers().GetValue(GrpcServerInterceptor.CacheTrailer));
            return response;
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
    }
}
