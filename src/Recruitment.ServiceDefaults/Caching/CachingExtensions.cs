using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Recruitment.ServiceDefaults.Caching;

namespace Microsoft.Extensions.Hosting;

/// <summary>Підключення дворівневого кешу (Лаб. 06) одним викликом у Program.cs сервісу.</summary>
public static class CachingExtensions
{
    /// <summary>
    /// <list type="number">
    /// <item><c>AddMemoryCache</c> з <c>SizeLimit</c> (L1) і статистикою для метрик;</item>
    /// <item><c>AddRedisDistributedCache("redis")</c> — IDistributedCache поверх Redis (L2). Рядок підключення
    /// <c>ConnectionStrings:redis</c> передає Aspire (WithReference у AppHost), в appsettings адреси Redis немає.
    /// Ім'я має збігатися з ім'ям ресурсу в AppHost. Інтеграція сама налаштовує повторні спроби з'єднання й трасування
    /// команд Redis. Без рядка підключення (тести, запуск без Aspire) L2 — пам'ять процесу: код той самий;</item>
    /// <item><see cref="ITwoLevelCache"/>, метрики, health check «cache», pub/sub-інвалідація L1 між екземплярами.</item>
    /// </list>
    /// </summary>
    public static TBuilder AddTwoLevelCache<TBuilder>(this TBuilder builder, string connectionName = "redis")
        where TBuilder : IHostApplicationBuilder
    {
        var section = builder.Configuration.GetSection(TwoLevelCacheOptions.SectionName);
        builder.Services.Configure<TwoLevelCacheOptions>(section);
        var options = section.Get<TwoLevelCacheOptions>() ?? new TwoLevelCacheOptions();

        builder.Services.AddMemoryCache(memory =>
        {
            memory.SizeLimit = options.L1SizeLimitKb; // кожен запис зобов'язаний мати Size (TwoLevelCache ставить КБ)
            memory.CompactionPercentage = 0.25;        // при переповненні звільнити чверть
            memory.TrackStatistics = true;             // для cache.l1.entries / cache.l1.size і health check
        });

        if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(connectionName)))
        {
            // Власний health check «cache» дає Degraded при недоступному Redis; типовий дав би Unhealthy.
            builder.AddRedisDistributedCache(connectionName, settings => settings.DisableHealthChecks = true);
        }
        else
        {
            builder.Services.AddDistributedMemoryCache();
            builder.Services.AddSingleton<AspNetCore.Hosting.IStartupFilter>(_ => new LogStartupFilter(connectionName));
        }

        builder.Services.AddHttpContextAccessor(); // CacheOutcomeTracker: X-Cache / x-cache і транспорт запиту
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.TryAddSingleton<CacheMetrics>();
        builder.Services.TryAddSingleton<CacheOutcomeTracker>();
        builder.Services.TryAddSingleton<CacheInvalidationBus>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<CacheInvalidationBus>());
        builder.Services.TryAddSingleton<TwoLevelCache>();
        builder.Services.TryAddSingleton<ITwoLevelCache>(sp => sp.GetRequiredService<TwoLevelCache>());

        builder.Services.AddHealthChecks().AddCheck<CacheHealthCheck>("cache", tags: ["ready"]);
        return builder;
    }

    /// <summary>Попередження в лозі, якщо L2 працює без Redis.</summary>
    private sealed class LogStartupFilter(string connectionName) : AspNetCore.Hosting.IStartupFilter
    {
        public Action<AspNetCore.Builder.IApplicationBuilder> Configure(Action<AspNetCore.Builder.IApplicationBuilder> next) =>
            app =>
            {
                app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("Recruitment.Cache")
                    .LogWarning("Connection string '{ConnectionName}' is not set: L2 cache is process memory, not Redis",
                        connectionName);
                next(app);
            };
    }
}
