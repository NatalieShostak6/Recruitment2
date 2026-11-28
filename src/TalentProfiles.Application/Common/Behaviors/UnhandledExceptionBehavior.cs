using Microsoft.Extensions.Logging;
using TalentProfiles.Application.Common.Exceptions;

namespace TalentProfiles.Application.Common.Behaviors;

/// <summary>
/// Behavior №2 — централізоване логування НЕОЧІКУВАНИХ винятків на рівні MediatR (збій MongoDB, баг у коді):
/// з повним stack trace і назвою запиту, якої вже не видно на рівні HTTP. Виняток не перехоплюється —
/// у HTTP-статус його перетворює глобальний IExceptionHandler у WebApi.
/// </summary>
public sealed class UnhandledExceptionBehavior<TRequest, TResponse>(
    ILogger<UnhandledExceptionBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        try
        {
            return await next(cancellationToken);
        }
        catch (Exception exception) when (!ExceptionLogging.IsExpected(exception)
                                          && exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Unhandled {ExceptionType} while handling {RequestName}",
                exception.GetType().Name, typeof(TRequest).Name);
            ExceptionLogging.MarkLogged(exception);
            throw;
        }
    }
}
