using Recruitment.ServiceDefaults.Caching;
using VacancyCatalog.Bll.Services;

namespace VacancyCatalog.Api.Caching;

public static class CatalogCachingExtensions
{
    /// <summary>
    /// Дворівневий кеш (L1 IMemoryCache + L2 Redis "redis" з AppHost) і кешувальні декоратори сервісів BLL.
    /// Викликати ПІСЛЯ <c>AddBusinessLogic</c>: декоратори обгортають уже зареєстровані реалізації.
    /// </summary>
    public static TBuilder AddCatalogCaching<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.AddTwoLevelCache();

        builder.Services.Decorate<IVacancyService, CachingVacancyService>();
        builder.Services.Decorate<ISkillService, CachingSkillService>();
        builder.Services.Decorate<ICompanyService, CachingCompanyService>();

        var warmUp = builder.Configuration.GetSection(CatalogWarmUpOptions.SectionName);
        builder.Services.Configure<CatalogWarmUpOptions>(warmUp);
        if (warmUp.GetValue<bool>(nameof(CatalogWarmUpOptions.Enabled)))
        {
            builder.Services.AddHostedService<CatalogCacheWarmupService>();
        }

        return builder;
    }
}
