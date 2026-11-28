using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TalentProfiles.Application;
using TalentProfiles.Application.Common.Mappings;
using TalentProfiles.Infrastructure;
using TalentProfiles.WebApi.Contracts;

namespace TalentProfiles.Tests.Support;

/// <summary>
/// DI-контейнер з тими самими реєстраціями шарів, що й у Program.cs (AddApplication, AddInfrastructure,
/// AutoMapper), але без HTTP. Для unit-тестів pipeline інфраструктуру підміняють моками.
/// </summary>
public static class TestServices
{
    public static IConfiguration Configuration(string connectionString = "mongodb://localhost:1",
        string database = "unused", bool seed = true) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MongoDb:ConnectionString"] = connectionString,
            ["MongoDb:DatabaseName"] = database,
            ["MongoDb:InitializeDatabase"] = "true",
            ["MongoDb:Seed"] = seed.ToString()
        }).Build();

    /// <summary>Application + AutoMapper без Infrastructure: залежності Domain/Application додає <paramref name="configure"/>.</summary>
    public static ServiceProvider ApplicationOnly(Action<IServiceCollection> configure, LogCollector? logs = null)
    {
        var services = new ServiceCollection();
        AddCommon(services, Configuration(), logs);
        configure(services);
        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <summary>Повний стек Application + Infrastructure на справжній MongoDB.</summary>
    public static ServiceProvider Full(string connectionString, string database, bool seed = true, LogCollector? logs = null)
    {
        var services = new ServiceCollection();
        var configuration = Configuration(connectionString, database, seed);
        AddCommon(services, configuration, logs);
        services.AddInfrastructure(configuration);
        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <summary>Те, що робить хост на старті: створення колекцій та індексів, потім сідінг.</summary>
    public static async Task StartHostedServicesAsync(this IServiceProvider provider)
    {
        foreach (var service in provider.GetServices<IHostedService>())
        {
            await service.StartAsync(CancellationToken.None);
        }
    }

    private static void AddCommon(IServiceCollection services, IConfiguration configuration, LogCollector? logs)
    {
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Debug);
            if (logs is not null)
            {
                builder.AddProvider(logs);
            }
        });
        services.AddApplication(configuration);
        services.AddAutoMapper(cfg => cfg.AddMaps(typeof(MappingProfile).Assembly, typeof(ApiMappingProfile).Assembly));
    }
}
