namespace TalentProfiles.Application.Common.Behaviors;

/// <summary>
/// Behavior №3 — запускає ВСІ валідатори FluentValidation для запиту (синхронні й асинхронні з
/// запитом до MongoDB), збирає всі помилки разом і кидає <see cref="ValidationException"/>.
/// Обробник при цьому не викликається: некоректні дані відхиляються до нього.
/// </summary>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (validators.Any())
        {
            var context = new ValidationContext<TRequest>(request);
            var results = await Task.WhenAll(validators.Select(v => v.ValidateAsync(context, cancellationToken)));
            var failures = results.SelectMany(r => r.Errors).Where(f => f is not null).ToList();

            if (failures.Count > 0)
            {
                throw new ValidationException(failures); // обробник не викличеться
            }
        }

        return await next(cancellationToken);
    }
}
