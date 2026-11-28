using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using VacancyCatalog.Domain.Exceptions;
using FluentValidationException = FluentValidation.ValidationException;

namespace VacancyCatalog.Api.Infrastructure;

/// <summary>
/// ЄДИНИЙ глобальний обробник невиловлених винятків (IExceptionHandler + AddProblemDetails).
/// Мапінг: ValidationException → 400 (ValidationProblemDetails з errors по полях),
/// EntityNotFoundException → 404, ConflictException і DomainException → 409, решта → 500.
/// Опис безпечний для production; технічні деталі 500-ї — лише в Development.
/// Кожен виняток логується РІВНО ОДИН РАЗ — тут (контролери й сервіси не мають try/catch).
/// </summary>
public sealed class ExceptionToProblemDetailsHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<ExceptionToProblemDetailsHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            // Клієнт сам розірвав з'єднання — відповідати нікому.
            logger.LogInformation("Request was cancelled by the client");
            httpContext.Response.StatusCode = 499;
            return true;
        }

        var problem = exception switch
        {
            ValidationException validation => Validation(validation.Errors),
            FluentValidationException fluent => Validation(fluent.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray())),
            EntityNotFoundException => Problem(StatusCodes.Status404NotFound, "Resource not found.",
                exception.Message, "https://tools.ietf.org/html/rfc9110#section-15.5.5"),
            ConflictException => Problem(StatusCodes.Status409Conflict, "Conflict with the current state.",
                exception.Message, "https://tools.ietf.org/html/rfc9110#section-15.5.10"),
            DomainException => Problem(StatusCodes.Status409Conflict, "Business rule violation.",
                exception.Message, "https://tools.ietf.org/html/rfc9110#section-15.5.10"),
            _ => Problem(StatusCodes.Status500InternalServerError, "An unexpected error occurred.",
                environment.IsDevelopment() ? $"{exception.GetType().Name}: {exception.Message}" : null,
                "https://tools.ietf.org/html/rfc9110#section-15.6.1")
        };

        if (exception is ConflictException { ErrorCode: not null } conflict)
        {
            problem.Extensions["errorCode"] = conflict.ErrorCode;
        }

        problem.Instance = $"{httpContext.Request.Method} {httpContext.Request.Path}";

        if (problem.Status >= 500)
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            // 4xx — очікувані ситуації: без stack trace і без тіла запиту (жодних PII у логах).
            logger.LogWarning("{ExceptionType} -> {StatusCode}: {Message}",
                exception.GetType().Name, problem.Status, exception.Message);
        }

        httpContext.Response.StatusCode = problem.Status!.Value;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception
        });
    }

    private static ValidationProblemDetails Validation(IEnumerable<KeyValuePair<string, string[]>> errors) =>
        new(errors.ToDictionary(e => e.Key, e => e.Value))
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "One or more validation errors occurred.",
            Type = "https://tools.ietf.org/html/rfc9110#section-15.5.1"
        };

    private static ProblemDetails Problem(int status, string title, string? detail, string type) =>
        new() { Status = status, Title = title, Detail = detail, Type = type };
}
