using System.Diagnostics;
using Yarp.ReverseProxy.Model;

namespace Recruitment.ApiGateway;

/// <summary>
/// Підсумок кожного запиту через шлюз: метод, шлях, маршрут і кластер YARP, статус, тривалість, розмір відповіді,
/// IP клієнта (CorrelationId додає LogContext). Плюс метрики <see cref="GatewayMetrics"/>.
/// Рівень запису залежить від статусу: 5xx — Error, 4xx — Warning, решта — Information.
/// </summary>
public sealed class GatewayTrafficMiddleware(RequestDelegate next, ILogger<GatewayTrafficMiddleware> logger,
    GatewayMetrics metrics)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/health") || context.Request.Path.StartsWithSegments("/alive"))
        {
            await next(context);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var originalBody = context.Response.Body;
        var countingBody = new CountingStream(originalBody);
        context.Response.Body = countingBody;

        try
        {
            await next(context);
        }
        finally
        {
            context.Response.Body = originalBody;
            var elapsedMs = stopwatch.Elapsed.TotalMilliseconds;

            // Після проксування YARP лишає в контексті модель маршруту, за яким пішов запит.
            var proxy = context.Features.Get<IReverseProxyFeature>();
            var route = proxy?.Route.Config.RouteId ?? "(gateway)";
            var cluster = proxy?.Route.Config.ClusterId ?? "-";
            var status = context.Response.StatusCode;

            var level = status >= 500 ? LogLevel.Error : status >= 400 ? LogLevel.Warning : LogLevel.Information;
            logger.Log(level,
                "{Method} {Path} -> route {Route} (cluster {Cluster}): {StatusCode} in {ElapsedMs} ms, {ResponseBytes} bytes, client {ClientIp}",
                context.Request.Method, context.Request.Path.Value, route, cluster, status,
                Math.Round(elapsedMs, 1), countingBody.BytesWritten, context.Connection.RemoteIpAddress?.ToString());

            metrics.RecordRequest(route, cluster, status, elapsedMs);
        }
    }

    /// <summary>Обгортка тіла відповіді, що рахує записані байти (відповіді сервісів зазвичай chunked — без Content-Length).</summary>
    private sealed class CountingStream(Stream inner) : Stream
    {
        public long BytesWritten { get; private set; }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            BytesWritten += count;
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
            BytesWritten += buffer.Length;
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await inner.WriteAsync(buffer, cancellationToken);
            BytesWritten += buffer.Length;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
