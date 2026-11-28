using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VacancyCatalog.Dal.Seeding;

namespace VacancyCatalog.Dal;

public static class DependencyInjection
{
    /// <summary>Ім'я рядка підключення (і ресурсу бази в Aspire AppHost).</summary>
    public const string ConnectionStringName = "VacancyCatalogDb";

    /// <summary>
    /// DbContext і Unit of Work — Scoped (один контекст на HTTP-запит), ініціалізатор бази — hosted service.
    /// </summary>
    public static IServiceCollection AddDataAccess(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));

        services.AddDbContext<CatalogDbContext>((provider, options) =>
        {
            // Рядок читається ліниво — при створенні контексту, а не при реєстрації
            // (API-тести з моками сервісів БД не потребують).
            var connectionString = configuration.GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException(
                    $"Connection string '{ConnectionStringName}' is not configured.");

            options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(maxRetryCount: 3));

            if (provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.SensitiveDataLogging)
            {
                options.EnableSensitiveDataLogging();
            }
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddHostedService<DatabaseInitializer>();

        return services;
    }
}
