using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace VacancyCatalog.Dal.Seeding;

/// <summary>Розділ конфігурації <c>Database</c>.</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Застосувати міграції під час старту (Development, Aspire, тести). У production — SQL-скрипт.</summary>
    public bool ApplyMigrations { get; set; }

    /// <summary>Програмний сідінг після міграцій. У середовищі Production ігнорується.</summary>
    public bool Seed { get; set; }

    /// <summary>Значення параметрів у лозі SQL-команд EF Core (лише для розробки).</summary>
    public bool SensitiveDataLogging { get; set; }
}

/// <summary>
/// Запускається разом із застосунком ДО прийому HTTP-запитів: MigrateAsync() → сідінг.
/// Обидва кроки вмикаються конфігурацією, тож у CI/CD і production їх можна вимкнути
/// і застосовувати міграції згенерованим SQL-скриптом.
/// </summary>
public sealed class DatabaseInitializer(
    IServiceProvider services,
    IOptions<DatabaseOptions> options,
    IHostEnvironment environment,
    ILogger<DatabaseInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.ApplyMigrations && !settings.Seed)
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();

        if (settings.ApplyMigrations)
        {
            var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
            logger.LogInformation("Applying {Count} pending migration(s): {Migrations}", pending.Count, pending);
            await db.Database.MigrateAsync(cancellationToken);
        }

        if (settings.Seed)
        {
            if (environment.IsProduction())
            {
                logger.LogWarning("Seeding is disabled in the Production environment");
                return;
            }

            await CatalogDataSeeder.SeedAsync(db, logger, cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
