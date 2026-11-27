using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Domain.Exceptions;

namespace Recruitment.Api.Infrastructure;

/// <summary>
/// ЄДИНИЙ глобальний обробник винятків: доменні винятки → HTTP-статус у форматі ProblemDetails
/// (RFC 9457). Контролери не містять try/catch.
/// <list type="bullet">
/// <item>ValidationException → 400 (ValidationProblemDetails з полем errors)</item>
/// <item>NotFoundException → 404</item>
/// <item>BusinessConflictException → 409</item>
/// <item>усе інше → 500 без внутрішніх подробиць</item>
/// </list>
/// </summary>
public sealed class DomainExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<DomainExceptionHandler> logger) : IExceptionHandler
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
            ValidationException validation => new ValidationProblemDetails(
                validation.Errors.ToDictionary(e => e.Key, e => e.Value))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "One or more validation errors occurred.",
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.1"
            },
            NotFoundException => new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Resource not found.",
                Detail = exception.Message,
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.5"
            },
            BusinessConflictException => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Business rule violation.",
                Detail = exception.Message,
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.10"
            },
            _ => new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Type = "https://tools.ietf.org/html/rfc9110#section-15.6.1"
            }
        };

        if (exception is BusinessConflictException { ErrorCode: not null } conflict)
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
            // 4xx — очікувані ситуації: без stack trace, без тіла запиту (немає секретів/PII у логах).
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
}
