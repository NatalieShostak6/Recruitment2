using Microsoft.Extensions.DependencyInjection;

namespace Recruitment.ServiceDefaults.Caching;

public static class DecoratorExtensions
{
    /// <summary>
    /// Обгортає вже зареєстровану реалізацію <typeparamref name="TService"/> декоратором (патерн Decorator):
    /// <c>IVacancyService</c> → <c>CachingVacancyService(VacancyService)</c>. Бізнес-логіка про кеш не знає, а
    /// споживачі (контролери, gRPC-сервіси) отримують кешовану версію через той самий інтерфейс.
    /// Час життя зберігається (scoped лишається scoped). Пізніша реєстрація того самого інтерфейсу (мок у тестах)
    /// заміняє весь ланцюжок.
    /// </summary>
    public static IServiceCollection Decorate<TService, TDecorator>(this IServiceCollection services)
        where TService : class
        where TDecorator : class, TService
    {
        var inner = services.LastOrDefault(d => d.ServiceType == typeof(TService) && !d.IsKeyedService)
                    ?? throw new InvalidOperationException($"{typeof(TService).Name} is not registered; nothing to decorate.");
        services.Remove(inner);
        services.Add(ServiceDescriptor.Describe(typeof(TService),
            provider => ActivatorUtilities.CreateInstance<TDecorator>(provider, CreateInner(provider, inner)),
            inner.Lifetime));
        return services;
    }

    private static object CreateInner(IServiceProvider provider, ServiceDescriptor descriptor) =>
        descriptor.ImplementationInstance
        ?? descriptor.ImplementationFactory?.Invoke(provider)
        ?? ActivatorUtilities.GetServiceOrCreateInstance(provider, descriptor.ImplementationType!);
}
