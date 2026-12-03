using System.Diagnostics;
using Recruitment.ApiGateway;
using Recruitment.ServiceDefaults.Correlation;
using Yarp.ReverseProxy;

var builder = WebApplication.CreateBuilder(args);

// Те саме логування (Serilog), трасування (OpenTelemetry) і health checks, що й у мікросервісах.
builder.AddServiceDefaults();

// Помилки самого шлюзу (невідомий маршрут, недоступний сервіс) — ProblemDetails з correlationId і traceId.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions.TryAdd("traceId", Activity.Current?.Id ?? context.HttpContext.TraceIdentifier);
    if (CorrelationIdMiddleware.Get(context.HttpContext) is { } correlationId)
    {
        context.ProblemDetails.Extensions.TryAdd("correlationId", correlationId);
    }
});

builder.Services.AddSingleton<GatewayMetrics>();

// Маршрути й кластери — у розділі ReverseProxy appsettings.json. Адреси кластерів — логічні імена ресурсів
// AppHost (https+http://recruitment-api): реальні host:port підставляє service discovery Aspire.
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();

var app = builder.Build();

// Порядок важливий: CorrelationId генерується ДО YARP — записаний у Request.Headers, він дійде до сервісу.
app.UseCorrelationId();
app.UseMiddleware<GatewayTrafficMiddleware>(); // підсумок запиту: маршрут, статус, тривалість, розмір + метрики
app.UseStatusCodePages();                      // 404 для невідомих шляхів — теж ProblemDetails

// Довідка: які маршрути обслуговує шлюз.
app.MapGet("/", (IProxyStateLookup proxyState) => new
{
    Service = "Recruitment API Gateway",
    Routes = proxyState.GetRoutes()
        .Select(route => new
        {
            route.Config.RouteId,
            route.Config.Match.Path,
            route.Config.ClusterId,
            route.Config.Order,
        })
        .OrderBy(route => route.Order).ThenBy(route => route.Path),
});

// Власний конвеєр проксі = стандартні кроки YARP + логування рішення про маршрутизацію та помилок сервісів.
app.MapReverseProxy(proxy =>
{
    proxy.UseSessionAffinity();
    proxy.UseLoadBalancing();
    proxy.UsePassiveHealthChecks();
    proxy.UseMiddleware<ProxyRoutingMiddleware>();
});

app.MapDefaultEndpoints();

app.Run();
