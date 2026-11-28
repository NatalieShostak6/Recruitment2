using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Recruitment.Platform.Tests.Support;

/// <summary>
/// Підставний «сервіс»: відповідає за шляхом запиту (без query). Невідомий шлях — 404. Обробник може кинути виняток
/// (сервіс недоступний) або чекати (перевірка паралельності). Записує, які запити прийшли й з якими заголовками.
/// </summary>
public sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Dictionary<string, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _routes = new();

    public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();

    public FakeHttpHandler Json(string path, object body) =>
        On(path, (_, _) => Task.FromResult(JsonResponse(body)));

    public FakeHttpHandler Fail(string path, Exception exception) =>
        On(path, (_, _) => Task.FromException<HttpResponseMessage>(exception));

    public FakeHttpHandler On(string path, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        _routes[path] = handler;
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        return _routes.TryGetValue(request.RequestUri!.AbsolutePath, out var handler)
            ? handler(request, cancellationToken)
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    public static HttpResponseMessage JsonResponse(object body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8,
            "application/json"),
    };
}
