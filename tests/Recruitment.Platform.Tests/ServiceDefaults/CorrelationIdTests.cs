using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Recruitment.Platform.Tests.Support;
using Recruitment.ServiceDefaults.Correlation;

namespace Recruitment.Platform.Tests.ServiceDefaults;

public sealed class CorrelationIdTests
{
    private const string Header = CorrelationIdMiddleware.HeaderName;

    [Fact]
    public async Task Missing_header_gets_a_new_guid_visible_downstream_and_in_the_response()
    {
        using var host = await StartAsync();
        var response = await host.GetTestClient().GetAsync("/echo");

        var returned = Assert.Single(response.Headers.GetValues(Header));
        Assert.True(Guid.TryParse(returned, out _));
        // Middleware записав той самий id у Request.Headers — так його бачать YARP і CorrelationIdHandler.
        Assert.Equal($"{returned}|{returned}", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Safe_client_value_is_kept()
    {
        using var host = await StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, "/echo") { Headers = { { Header, "support-ticket-42" } } };

        var response = await host.GetTestClient().SendAsync(request);

        Assert.Equal("support-ticket-42", Assert.Single(response.Headers.GetValues(Header)));
    }

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("an-id-that-is-way-too-long-to-be-trusted-0123456789-0123456789-0123456789")]
    public async Task Unsafe_client_value_is_replaced(string unsafeValue)
    {
        using var host = await StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, "/echo");
        request.Headers.TryAddWithoutValidation(Header, unsafeValue);

        var response = await host.GetTestClient().SendAsync(request);

        Assert.True(Guid.TryParse(Assert.Single(response.Headers.GetValues(Header)), out _));
    }

    [Fact]
    public async Task Handler_adds_correlation_id_of_the_current_request_to_outgoing_calls_once()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[Header] = "abc-123";
        var backend = new FakeHttpHandler().Json("/x", new { });
        var handler = new CorrelationIdHandler(new HttpContextAccessor { HttpContext = context }) { InnerHandler = backend };
        using var client = new HttpClient(handler) { BaseAddress = new("http://svc") };

        var request = new HttpRequestMessage(HttpMethod.Get, "/x");
        await client.SendAsync(request);
        await new HttpMessageInvoker(handler).SendAsync(request, CancellationToken.None); // повтор (retry) того ж запиту

        Assert.Equal(["abc-123"], request.Headers.GetValues(Header));
    }

    private static async Task<IHost> StartAsync()
    {
        var host = new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services => services.AddLogging())
                .Configure(app =>
                {
                    app.UseCorrelationId();
                    app.Run(context => context.Response.WriteAsync(
                        $"{CorrelationIdMiddleware.Get(context)}|{context.Request.Headers[Header]}"));
                }))
            .Build();
        await host.StartAsync();
        return host;
    }
}
