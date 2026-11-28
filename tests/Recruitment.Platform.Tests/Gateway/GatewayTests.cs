using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Recruitment.ApiGateway;
using Recruitment.Platform.Tests.Support;
using Yarp.ReverseProxy.Forwarder;

namespace Recruitment.Platform.Tests.Gateway;

/// <summary>
/// Справжній Gateway (Program.cs + appsettings.json з маршрутами) у пам'яті. Логічні імена сервісів резолвить
/// service discovery з конфігурації services:*, а замість мережі YARP шле запити в <see cref="FakeHttpHandler"/>.
/// </summary>
public sealed class GatewayTests : IDisposable
{
    private const string Header = "X-Correlation-Id";
    private readonly FakeHttpHandler _backend = new();
    private readonly WebApplicationFactory<GatewayMetrics> _factory;

    public GatewayTests()
    {
        _factory = new WebApplicationFactory<GatewayMetrics>().WithWebHostBuilder(builder =>
        {
            // Так Aspire передає адреси сервісів (WithReference): services__<ім'я>__<endpoint>__0.
            builder.UseSetting("services:recruitment-api:https:0", "https://hiring.test");
            builder.UseSetting("services:vacancy-catalog-api:https:0", "https://catalog.test");
            builder.UseSetting("services:talent-profiles-api:https:0", "https://talent.test");
            builder.UseSetting("services:aggregator:https:0", "https://aggregator.test");
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IForwarderHttpClientFactory>(new FakeForwarderFactory(_backend)));
        });
    }

    [Theory]
    [InlineData("/api/candidates/1", "hiring.test", "/api/candidates/1")]
    [InlineData("/api/applications", "hiring.test", "/api/applications")]
    [InlineData("/api/hiring/vacancies/3", "hiring.test", "/api/vacancies/3")] // transform шляху
    [InlineData("/api/vacancies/3", "catalog.test", "/api/vacancies/3")]
    [InlineData("/api/skills", "catalog.test", "/api/skills")]
    [InlineData("/api/interview-notes/stats/by-vacancy", "talent.test", "/api/interview-notes/stats/by-vacancy")]
    [InlineData("/api/aggregator/applications/1/full", "aggregator.test", "/api/aggregator/applications/1/full")]
    public async Task Routes_requests_to_the_service_resolved_by_logical_name(string path, string host, string upstreamPath)
    {
        _backend.On(upstreamPath, (request, _) =>
        {
            // Справжній сервіс повертає той самий X-Correlation-Id — клієнт усе одно має отримати одне значення.
            var response = FakeHttpHandler.JsonResponse(new { ok = true });
            response.Headers.Add(Header, request.Headers.GetValues(Header));
            return Task.FromResult(response);
        });

        var response = await _factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var upstream = Assert.Single(_backend.Requests);
        Assert.Equal(host, upstream.RequestUri!.Host);
        Assert.Equal(upstreamPath, upstream.RequestUri.AbsolutePath);

        // CorrelationId згенеровано в Gateway, передано сервісу й повернуто клієнту — одне й те саме значення.
        var correlationId = Assert.Single(response.Headers.GetValues(Header));
        Assert.True(Guid.TryParse(correlationId, out _));
        Assert.Equal(correlationId, Assert.Single(upstream.Headers.GetValues(Header)));
    }

    [Fact]
    public async Task Unavailable_service_returns_problem_details_with_correlation_id()
    {
        _backend.Fail("/api/resumes", new HttpRequestException("No connection could be made"));

        var response = await _factory.CreateClient().GetAsync("/api/resumes");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("Upstream service is unavailable", problem.GetProperty("title").GetString());
        Assert.Equal(Assert.Single(response.Headers.GetValues(Header)), problem.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Unknown_path_is_a_404_problem_and_never_reaches_services()
    {
        var response = await _factory.CreateClient().GetAsync("/api/unknown");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_backend.Requests);
    }

    public void Dispose() => _factory.Dispose();

    private sealed class FakeForwarderFactory(HttpMessageHandler handler) : IForwarderHttpClientFactory
    {
        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) => new(handler, disposeHandler: false);
    }
}
