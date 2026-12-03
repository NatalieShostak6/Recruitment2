using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Recruitment.Testing;

/// <summary>
/// gRPC-клієнт поверх TestServer (без мережі). Спільний для тестів усіх сервісів (файл підключено посиланням).
/// Клієнтський код з .proto генерує лише споживач (Aggregator),
/// тож дескриптори методів тут створюються так само, як у згенерованому клієнті: повне ім'я сервісу, ім'я методу,
/// protobuf-серіалізація повідомлень.
/// </summary>
public sealed class GrpcTestClient(GrpcChannel channel, string service)
{
    public static GrpcTestClient Create<TEntryPoint>(WebApplicationFactory<TEntryPoint> factory, string service)
        where TEntryPoint : class
    {
        var handler = new ResponseVersionHandler { InnerHandler = factory.Server.CreateHandler() };
        var channel = GrpcChannel.ForAddress("https://localhost", new GrpcChannelOptions { HttpHandler = handler });
        return new GrpcTestClient(channel, service);
    }

    public async Task<GrpcResult<TResponse>> CallAsync<TRequest, TResponse>(string method, TRequest request,
        Metadata? headers = null)
        where TRequest : class, IMessage<TRequest>, new()
        where TResponse : class, IMessage<TResponse>, new()
    {
        var descriptor = new Method<TRequest, TResponse>(MethodType.Unary, service, method,
            Marshaller<TRequest>(), Marshaller<TResponse>());
        using var call = channel.CreateCallInvoker()
            .AsyncUnaryCall(descriptor, null, new CallOptions(headers), request);
        var response = await call.ResponseAsync;
        return new GrpcResult<TResponse>(response, await call.ResponseHeadersAsync, call.GetTrailers());
    }

    private static Marshaller<T> Marshaller<T>() where T : class, IMessage<T>, new()
    {
        var parser = new MessageParser<T>(() => new T());
        return Marshallers.Create(message => message.ToByteArray(), parser.ParseFrom);
    }

    /// <summary>TestServer відповідає з версією HTTP/1.1, а клієнт gRPC вимагає HTTP/2 — як у прикладах Microsoft.</summary>
    private sealed class ResponseVersionHandler : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            response.Version = request.Version;
            return response;
        }
    }
}

public sealed record GrpcResult<T>(T Response, Metadata Headers, Metadata Trailers)
{
    /// <summary>Trailer <c>x-cache</c>: звідки сервер узяв дані (vacancy=MISS / HIT-L1 / HIT-L2).</summary>
    public string? Cache => Trailers.GetValue("x-cache");
}
