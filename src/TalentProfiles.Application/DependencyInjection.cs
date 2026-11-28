using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TalentProfiles.Application.Common.Behaviors;

namespace TalentProfiles.Application;

public static class DependencyInjection
{
    /// <summary>
    /// MediatR (обробники команд і запитів + pipeline behaviors) і валідатори FluentValidation — автоматичним
    /// скануванням збірки. Порядок AddOpenBehavior = порядок виконання (перший — зовнішній):
    /// Logging → UnhandledException → Validation → Performance → обробник.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddMediatR(cfg =>
        {
            // Community-ключ Lucky Penny (MediatR 13+, AutoMapper 15+). Без ключа все працює, але в лог іде попередження.
            var licenseKey = configuration["LuckyPenny:LicenseKey"];
            if (!string.IsNullOrWhiteSpace(licenseKey))
            {
                cfg.LicenseKey = licenseKey;
            }

            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));            // 1 — зовнішній: бачить усе, включно з відмовою валідації
            cfg.AddOpenBehavior(typeof(UnhandledExceptionBehavior<,>)); // 2 — неочікувані винятки зі stack trace
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));         // 3 — некоректний запит далі не йде
            cfg.AddOpenBehavior(typeof(PerformanceBehavior<,>));        // 4 — біля обробника: час роботи з MongoDB
        });

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        return services;
    }
}
