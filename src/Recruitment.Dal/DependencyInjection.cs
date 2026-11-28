using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recruitment.Dal.Infrastructure;
using Recruitment.Dal.Initialization;
using Recruitment.Dal.Repositories.AdoNet;
using Recruitment.Dal.Repositories.Dapper;
using Recruitment.Dal.Repositories.Interfaces;

namespace Recruitment.Dal;

public static class DependencyInjection
{
    /// <summary>
    /// Реєструє шар доступу до даних. DbSession, репозиторії та Unit of Work — Scoped:
    /// одне з'єднання й одна (за потреби) транзакція на HTTP-запит.
    /// </summary>
    public static IServiceCollection AddDataAccess(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));

        services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();
        services.AddScoped<DbSession>();

        services.AddScoped<IVacancyRepository, VacancyRepository>();       // ADO.NET
        services.AddScoped<ICandidateRepository, CandidateRepository>();   // Dapper
        services.AddScoped<IApplicationRepository, ApplicationRepository>(); // Dapper
        services.AddScoped<IOfferRepository, OfferRepository>();           // Dapper

        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddHostedService<DatabaseInitializer>();

        return services;
    }
}
