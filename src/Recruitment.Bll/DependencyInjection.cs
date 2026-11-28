using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recruitment.Bll.Services;
using Recruitment.Dal;

namespace Recruitment.Bll;

public static class DependencyInjection
{
    /// <summary>
    /// Реєструє бізнес-логіку разом із DAL. API викликає лише цей метод і не знає про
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

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ICandidateService, CandidateService>();
        services.AddScoped<IVacancyService, VacancyService>();
        services.AddScoped<IApplicationService, ApplicationService>();

        return services;
    }
}
