using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using TalentProfiles.Application.Common.Exceptions;
using TalentProfiles.Domain.Exceptions;
using ValidationException = FluentValidation.ValidationException;

namespace TalentProfiles.WebApi.ErrorHandling;

/// <summary>
/// Глобальний обробник невиловлених винятків (IExceptionHandler + AddProblemDetails): кожна помилка, зокрема
/// MongoDB-специфічна, стає стандартизованим ProblemDetails з правильним HTTP-статусом.
/// <code>
/// ValidationException (FluentValidation)        → 400 (ValidationProblemDetails, помилки по полях)
/// DomainException                               → 400
/// NotFoundException                             → 404
/// ConflictException (у т. ч. конфлікт версій)   → 409
/// MongoWriteException / MongoBulkWriteException
///     з DuplicateKey (unique-індекс)            → 409; інші помилки запису → 400
/// MongoConnectionException, timeout вибору сервера → 503
/// решта                                         → 500 (деталі — лише в Development)
/// </code>
/// Логування: виняток, який уже записав pipeline MediatR (з назвою й тілом запиту), тут повторно не пишеться.
/// </summary>
public sealed partial class ProblemDetailsExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<ProblemDetailsExceptionHandler> logger) : IExceptionHandler
{
    private const string Rfc = "https://tools.ietf.org/html/rfc9110#section-";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Request was cancelled by the client");
            httpContext.Response.StatusCode = 499; // клієнт сам розірвав з'єднання — відповідати нікому
            return true;
        }

        var problem = exception switch
        {
            ValidationException validation => Validation(validation),
            DomainException => Problem(StatusCodes.Status400BadRequest, "Business rule violation.", exception.Message, "15.5.1"),
            NotFoundException => Problem(StatusCodes.Status404NotFound, "Resource not found.", exception.Message, "15.5.5"),
            ConflictException conflict => WithCode(
                Problem(StatusCodes.Status409Conflict, "Conflict with the current state.", exception.Message, "15.5.10"),
                conflict.ErrorCode),
            MongoWriteException { WriteError.Category: ServerErrorCategory.DuplicateKey } write => DuplicateKey(write.WriteError.Message),
            MongoBulkWriteException bulk when bulk.WriteErrors.Any(e => e.Category == ServerErrorCategory.DuplicateKey) =>
                DuplicateKey(bulk.WriteErrors.First(e => e.Category == ServerErrorCategory.DuplicateKey).Message),
            MongoWriteException write => Problem(StatusCodes.Status400BadRequest, "The database rejected the document.",
                $"MongoDB write error {write.WriteError.Code} ({write.WriteError.Category}).", "15.5.1"),
            MongoConnectionException or TimeoutException => Problem(StatusCodes.Status503ServiceUnavailable,
                "The database is temporarily unavailable.", "Please retry later.", "15.6.4"),
            _ => Problem(StatusCodes.Status500InternalServerError, "An unexpected error occurred.",
                environment.IsDevelopment() ? $"{exception.GetType().Name}: {exception.Message}" : null, "15.6.1")
        };

        problem.Instance = $"{httpContext.Request.Method} {httpContext.Request.Path}";
        httpContext.Response.StatusCode = problem.Status!.Value;
        if (problem.Status == StatusCodes.Status503ServiceUnavailable)
        {
            httpContext.Response.Headers.RetryAfter = "5";
        }

        Log(exception, problem.Status.Value, httpContext);

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception
        });
    }

    private void Log(Exception exception, int status, HttpContext httpContext)
    {
        if (ExceptionLogging.IsLogged(exception))
        {
            logger.LogDebug("{ExceptionType} -> {StatusCode} (already logged by the MediatR pipeline)",
                exception.GetType().Name, status);
        }
        else if (status >= 500)
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path} -> {StatusCode}",
                httpContext.Request.Method, httpContext.Request.Path, status);
        }
        else
        {
            // 4xx — очікувані ситуації: без stack trace і без тіла запиту (жодних персональних даних у логах).
            logger.LogWarning("{ExceptionType} -> {StatusCode}: {Message}", exception.GetType().Name, status,
                exception.Message);
        }
    }

    private static ValidationProblemDetails Validation(ValidationException exception) =>
        new(exception.Errors
            .GroupBy(e => e.PropertyName, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray()))
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "One or more validation errors occurred.",
            Type = Rfc + "15.5.1"
        };

    /// <summary>
    /// Порушення unique-індексу. У відповідь іде лише назва індексу: значення ключа (<c>dup key: {...}</c>)
    /// можуть містити дані, яким не місце у відповіді API.
    /// </summary>
    private static ProblemDetails DuplicateKey(string mongoMessage)
    {
        var index = IndexName().Match(mongoMessage) is { Success: true } match ? match.Groups[1].Value : "unique index";
        var problem = Problem(StatusCodes.Status409Conflict, "Duplicate key.",
            $"A document with the same unique key already exists ({index}).", "15.5.10");
        problem.Extensions["errorCode"] = "duplicate_key";
        problem.Extensions["index"] = index;
        return problem;
    }

    private static ProblemDetails WithCode(ProblemDetails problem, string? errorCode)
    {
        if (errorCode is not null)
        {
            problem.Extensions["errorCode"] = errorCode;
        }

        return problem;
    }

    private static ProblemDetails Problem(int status, string title, string? detail, string section) =>
        new() { Status = status, Title = title, Detail = detail, Type = Rfc + section };

    [GeneratedRegex(@"index: (\S+)")]
    private static partial Regex IndexName();
}
