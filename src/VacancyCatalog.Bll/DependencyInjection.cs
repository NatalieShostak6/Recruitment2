using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VacancyCatalog.Bll.Services;
using VacancyCatalog.Dal;

namespace VacancyCatalog.Bll;

public static class DependencyInjection
{
    /// <summary>
    /// Реєструє бізнес-логіку разом із DAL. API викликає лише цей метод і не знає про DbContext чи
    /// репозиторії: залежності йдуть в один бік Api → Bll → Dal.
    /// </summary>
    public static IServiceCollection AddBusinessLogic(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDataAccess(configuration);

        // AutoMapper 15+ потребує ключа ліцензії (безкоштовний Community-ключ: automapper.io).
        // Без ключа мапінг працює, але в лог пишеться повідомлення про відсутню ліцензію.
        var licenseKey = configuration["AutoMapper:LicenseKey"];
        services.AddAutoMapper(cfg =>
        {
            if (!string.IsNullOrWhiteSpace(licenseKey))
            {
                cfg.LicenseKey = licenseKey;
            }
        }, typeof(DependencyInjection).Assembly);

        // Валідатори FluentValidation — у DI; контролери викликають їх явно.
        // Мова стандартних повідомлень — англійська, як і решта відповідей API (інакше залежить від локалі ОС).
        ValidatorOptions.Global.LanguageManager.Culture = CultureInfo.InvariantCulture;
        services.AddValidatorsFromAssemblyContaining(typeof(DependencyInjection), includeInternalTypes: true);

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IVacancyService, VacancyService>();
        services.AddScoped<ICompanyService, CompanyService>();
        services.AddScoped<ISkillService, SkillService>();

        return services;
    }
}
