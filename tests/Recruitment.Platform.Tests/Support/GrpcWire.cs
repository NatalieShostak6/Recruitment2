using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using Google.Protobuf;
using Grpc.Core;

namespace Recruitment.Platform.Tests.Support;

/// <summary>
/// gRPC «по дроту» для <see cref="FakeHttpHandler"/>: справжній gRPC-клієнт Aggregator (канал, interceptor, retry,
/// deadline, обробники HttpClient) говорить із підставним сервісом. Унарний gRPC — це HTTP/2 POST
/// <c>/{package}.{Service}/{Method}</c> з <c>content-type: application/grpc</c>; тіло — кадр: 1 байт ознаки стиснення
/// + 4 байти довжини (big-endian) + повідомлення protobuf; статус — у trailers <c>grpc-status</c>.
/// </summary>
public static class GrpcWire
{
    public static async Task<T> ReadRequestAsync<T>(HttpRequestMessage request, MessageParser<T> parser,
        CancellationToken cancellationToken) where T : IMessage<T>
    {
        var frame = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
        var length = (int)BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(1, 4));
        return parser.ParseFrom(frame, 5, length);
    }

    public static HttpResponseMessage Ok(IMessage message, string? cache = null) => Ok(message.ToByteArray(), cache);

    /// <summary>Відповідь із довільними байтами — так імітується сервер, зібраний з іншої версії .proto.</summary>
    public static HttpResponseMessage Ok(byte[] payload, string? cache = null)
    {
        var frame = new byte[5 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(1, 4), (uint)payload.Length);
        payload.CopyTo(frame, 5);

        var response = Response(new ByteArrayContent(frame));
        response.TrailingHeaders.Add("grpc-status", "0");
        if (cache is not null)
        {
            response.TrailingHeaders.Add("x-cache", cache); // як GrpcServerInterceptor сервісів
        }

        return response;
    }

    /// <summary>Помилка — відповідь «лише trailers»: статус одразу в заголовках, тіла немає.</summary>
    public static HttpResponseMessage Error(StatusCode status, string message)
    {
        var response = Response(new ByteArrayContent([]));
        response.Headers.Add("grpc-status", ((int)status).ToString(CultureInfo.InvariantCulture));
        response.Headers.Add("grpc-message", message);
        return response;
    }

    /// <summary>Маршрут gRPC-методу: запит розбирається, <c>null</c> від <paramref name="respond"/> — NOT_FOUND.</summary>
    public static FakeHttpHandler OnGrpc<TRequest>(this FakeHttpHandler handler, string method, MessageParser<TRequest> parser,
        Func<TRequest, IMessage?> respond, string? cache = null) where TRequest : IMessage<TRequest> =>
        handler.On(method, async (request, cancellationToken) =>
            respond(await ReadRequestAsync(request, parser, cancellationToken)) is { } message
                ? Ok(message, cache)
                : Error(StatusCode.NotFound, "not found"));

    private static HttpResponseMessage Response(HttpContent content)
    {
        content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
        return new HttpResponseMessage(HttpStatusCode.OK) { Version = HttpVersion.Version20, Content = content };
    }
}
