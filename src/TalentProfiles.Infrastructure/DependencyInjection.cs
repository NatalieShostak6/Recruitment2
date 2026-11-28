using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Domain.Interfaces;
using TalentProfiles.Infrastructure.Persistence;
using TalentProfiles.Infrastructure.Persistence.Queries;
using TalentProfiles.Infrastructure.Persistence.Repositories;
using TalentProfiles.Infrastructure.Seeding;

namespace TalentProfiles.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// MongoDB: BSON-мапінг, налаштування, контекст, реалізації інтерфейсів Domain (репозиторії) й Application
    /// (читальні запити), а також створення індексів і сідінг на старті.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        MongoMappings.Register(); // один раз, до першого звернення до БД

        services.AddOptions<MongoDbOptions>()
            .Bind(configuration.GetSection(MongoDbOptions.SectionName))
            .PostConfigure(options =>
            {
                // Під Aspire рядок підключення приходить як ConnectionStrings__TalentProfilesDb (з іменем бази в URL).
                var aspire = configuration.GetConnectionString(MongoDbOptions.AspireConnectionName);
                if (!string.IsNullOrWhiteSpace(aspire))
                {
                    options.ConnectionString = aspire;
                    options.DatabaseName = MongoUrl.Create(aspire).DatabaseName ?? options.DatabaseName;
                }
            })
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "MongoDb:ConnectionString is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.DatabaseName), "MongoDb:DatabaseName is required.")
            .ValidateOnStart();

        services.AddSingleton<MongoDbContext>();
        services.AddSingleton<IMongoClient>(sp => sp.GetRequiredService<MongoDbContext>().Client);

        // Сторона запису (Domain) і сторона читання (Application) — різні інтерфейси, різні реалізації.
        services.AddScoped<IResumeRepository, ResumeRepository>();
        services.AddScoped<IInterviewNoteRepository, InterviewNoteRepository>();
        services.AddScoped<IResumeQueries, ResumeQueries>();
        services.AddScoped<IInterviewNoteQueries, InterviewNoteQueries>();

        // Hosted services стартують по черзі в порядку реєстрації: спершу колекції й індекси, потім дані.
        services.AddScoped<IDataSeeder, ResumeSeeder>();
        services.AddScoped<IDataSeeder, InterviewNoteSeeder>();
        services.AddHostedService<IndexCreationService>();
        services.AddHostedService<DataSeedingService>();

        return services;
    }
}
