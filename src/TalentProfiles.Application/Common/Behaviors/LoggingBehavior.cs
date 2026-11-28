using System.Diagnostics;
using Microsoft.Extensions.Logging;
using TalentProfiles.Application.Common.Exceptions;

namespace TalentProfiles.Application.Common.Behaviors;

/// <summary>
/// Behavior №1 (зовнішній) — структуроване логування кожної команди й запиту: що прийшло, чим завершилось
/// і скільки тривало. Якщо ValidationBehavior відхилив запит, тут видно, що обробник НЕ виконувався.
/// Тіло запиту пишеться як структурована властивість (<c>{@Request}</c>), крім запитів з персональними даними.
/// </summary>
public sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        if (request is IContainsPersonalData)
        {
            logger.LogInformation("Handling {RequestName} (payload hidden: personal data)", requestName);
        }
        else
        {
            logger.LogInformation("Handling {RequestName} {@Request}", requestName, request);
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var response = await next(cancellationToken);
            logger.LogInformation("Handled {RequestName} in {ElapsedMs} ms -> {ResponseType}",
                requestName, stopwatch.ElapsedMilliseconds, DescribeResponse(response));
            return response;
        }
        catch (ValidationException validation)
        {
            logger.LogWarning(
                "{RequestName} rejected by validation in {ElapsedMs} ms, handler was NOT executed: {@ValidationErrors}",
                requestName, stopwatch.ElapsedMilliseconds,
                validation.Errors.Select(e => new { e.PropertyName, e.ErrorMessage }));
            ExceptionLogging.MarkLogged(validation);
            throw;
        }
        catch (Exception exception) when (ExceptionLogging.IsExpected(exception))
        {
            logger.LogWarning("{RequestName} failed in {ElapsedMs} ms: {ExceptionType}: {ExceptionMessage}",
                requestName, stopwatch.ElapsedMilliseconds, exception.GetType().Name, exception.Message);
            ExceptionLogging.MarkLogged(exception);
            throw;
        }
    }

    private static string DescribeResponse(TResponse response) => response switch
    {
        null or Unit => "no content",
        string id => $"\"{id}\"",
        _ => typeof(TResponse).Name
    };
}
