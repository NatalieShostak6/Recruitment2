using Grpc.Core;
using Grpc.Net.Client.Configuration;
using Hiring.Grpc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Recruitment.Aggregator.Clients.GrpcSources;
using Recruitment.ServiceDefaults.Grpc;
using TalentProfiles.Grpc;
using VacancyCatalog.Grpc;

namespace Recruitment.Aggregator.Clients;

/// <summary>Вибір транспорту на поточний запит: конфігурація, а в Development — ще й заголовок (для порівняння).</summary>
public sealed class UpstreamTransportSelector(IOptions<UpstreamOptions> options, IHttpContextAccessor accessor)
{
    public const string HeaderName = "X-Aggregator-Transport";

    public UpstreamTransport Current =>
        options.Value.AllowTransportOverride
        && accessor.HttpContext?.Request.Headers[HeaderName].ToString() is { Length: > 0 } requested
        && Enum.TryParse<UpstreamTransport>(requested, ignoreCase: true, out var transport)
            ? transport
            : options.Value.Transport;
}

public static class UpstreamRegistration
{
    /// <summary>
    /// Обидва транспорти до трьох сервісів і вибір між ними. Адреса — ЛОГІЧНЕ ім'я ресурсу AppHost; реальну
    /// підставляє service discovery (той самий обробник ServiceDefaults, що й для HttpClient: gRPC-клієнти
    /// створюються фабрикою HttpClient і отримують її обробники, зокрема X-Correlation-Id → метадані gRPC).
    /// </summary>
    public static WebApplicationBuilder AddUpstreamSources(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        services.Configure<UpstreamOptions>(builder.Configuration.GetSection(UpstreamOptions.SectionName));

        // ---- REST (Лаб. 05): "https+http" — HTTPS, якщо сервіс його має, інакше HTTP ----
        services.AddHttpClient<HiringClient>(client => client.BaseAddress = new($"https+http://{Upstreams.Hiring}"));
        services.AddHttpClient<CatalogClient>(client => client.BaseAddress = new($"https+http://{Upstreams.Catalog}"));
        services.AddHttpClient<TalentProfilesClient>(client => client.BaseAddress = new($"https+http://{Upstreams.TalentProfiles}"));

        // Агрегатор має відповісти швидко й тоді, коли сервіс лежить: коротший таймаут спроби й один швидкий повтор
        // замість типових трьох з експоненційною паузою (детальніше про resilience — Лаб. 07).
        services.ConfigureAll<HttpStandardResilienceOptions>(options =>
        {
            options.Retry.MaxRetryAttempts = 1;
            options.Retry.Delay = TimeSpan.FromMilliseconds(200);
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(5);
        });

        // ---- gRPC (Лаб. 06): лише HTTPS — HTTP/2 узгоджується через ALPN ----
        services.TryAddSingleton<GrpcTelemetry>();
        services.TryAddSingleton<GrpcClientInterceptor>();
        AddGrpcClient<HiringService.HiringServiceClient>(services, Upstreams.Hiring);
        AddGrpcClient<CatalogService.CatalogServiceClient>(services, Upstreams.Catalog);
        AddGrpcClient<TalentProfilesService.TalentProfilesServiceClient>(services, Upstreams.TalentProfiles);
        services.AddSingleton<GrpcUnary>();
        services.AddScoped<HiringGrpcSource>();
        services.AddScoped<CatalogGrpcSource>();
        services.AddScoped<TalentProfilesGrpcSource>();

        // ---- вибір на запит ----
        services.AddScoped<UpstreamTransportSelector>();
        services.AddScoped<IHiringSource>(sp => Pick<IHiringSource, HiringGrpcSource, HiringClient>(sp));
        services.AddScoped<ICatalogSource>(sp => Pick<ICatalogSource, CatalogGrpcSource, CatalogClient>(sp));
        services.AddScoped<ITalentProfilesSource>(sp => Pick<ITalentProfilesSource, TalentProfilesGrpcSource, TalentProfilesClient>(sp));

        return builder;
    }

    private static TSource Pick<TSource, TGrpc, THttp>(IServiceProvider services)
        where TGrpc : TSource where THttp : TSource where TSource : class =>
        services.GetRequiredService<UpstreamTransportSelector>().Current == UpstreamTransport.Grpc
            ? services.GetRequiredService<TGrpc>()
            : services.GetRequiredService<THttp>();

    // RemoveAllResilienceHandlers позначене як експериментальне (EXTEXP0001) — це офіційний спосіб прибрати обробник,
    // доданий для всіх клієнтів через ConfigureHttpClientDefaults у ServiceDefaults.
#pragma warning disable EXTEXP0001
    private static void AddGrpcClient<TClient>(IServiceCollection services, string upstream) where TClient : class =>
        services.AddGrpcClient<TClient>(options => options.Address = new Uri($"https://{upstream}"))
            .AddInterceptor<GrpcClientInterceptor>()
            .ConfigureChannel(channel =>
            {
                // Повтор — засобами gRPC: лише для UNAVAILABLE (сервіс не прийняв виклик), один раз, у межах deadline.
                channel.ServiceConfig = new ServiceConfig
                {
                    MethodConfigs =
                    {
                        new MethodConfig
                        {
                            Names = { MethodName.Default },
                            RetryPolicy = new RetryPolicy
                            {
                                MaxAttempts = 2,
                                InitialBackoff = TimeSpan.FromMilliseconds(200),
                                MaxBackoff = TimeSpan.FromSeconds(1),
                                BackoffMultiplier = 2,
                                RetryableStatusCodes = { StatusCode.Unavailable },
                            },
                        },
                    },
                };
                // Скасування клієнтом → OperationCanceledException (як у HttpClient), а не RpcException(Cancelled).
                channel.ThrowOperationCanceledOnCancellation = true;
            })
            // Стандартний resilience handler ServiceDefaults (повтори HTTP-запитів) не для gRPC: повтор POST з
            // потоковим тілом і власні таймаути конфліктують з deadline і retry policy каналу. Решта обробників
            // (service discovery, X-Correlation-Id, телеметрія) лишаються.
            .RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
}
