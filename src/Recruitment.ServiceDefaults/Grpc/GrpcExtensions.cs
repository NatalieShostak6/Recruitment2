using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Recruitment.ServiceDefaults.Grpc;

namespace Microsoft.Extensions.Hosting;

/// <summary>gRPC-сервер з однаковими для всіх мікросервісів налаштуваннями (Лаб. 06).</summary>
public static class GrpcExtensions
{
    /// <summary>
    /// <c>AddGrpc</c> + <see cref="GrpcServerInterceptor"/> (логи, метрики, атрибути span-ів, мапінг винятків,
    /// trailer <c>x-cache</c>) + reflection у Development (щоб викликати методи з Postman/grpcurl без .proto).
    /// gRPC працює поверх HTTP/2: endpoint HTTPS Kestrel лишається Http1AndHttp2 (REST через Gateway і gRPC на тому
    /// самому порту), протокол HTTP/2 узгоджується через ALPN.
    /// </summary>
    public static TBuilder AddGrpcServerDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.TryAddSingleton<GrpcTelemetry>();
        builder.Services.AddGrpc(options =>
        {
            options.Interceptors.Add<GrpcServerInterceptor>();
            // Повідомлення винятку в статусі — лише в Development; у Production клієнт бачить загальний текст.
            options.EnableDetailedErrors = builder.Environment.IsDevelopment();
        });

        if (builder.Environment.IsDevelopment())
        {
            builder.Services.AddGrpcReflection();
        }

        return builder;
    }

    /// <summary>Сервіс reflection (опис контрактів для інструментів) — лише в Development.</summary>
    public static WebApplication MapGrpcReflectionInDevelopment(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.MapGrpcReflectionService();
        }

        return app;
    }
}
