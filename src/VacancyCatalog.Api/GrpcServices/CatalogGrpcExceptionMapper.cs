using Grpc.Core;
using Recruitment.ServiceDefaults.Grpc;
using VacancyCatalog.Domain.Exceptions;
using FluentValidationException = FluentValidation.ValidationException;

namespace VacancyCatalog.Api.GrpcServices;

/// <summary>
/// Доменні винятки каталогу → статуси gRPC; та сама таблиця, що й ExceptionToProblemDetailsHandler для REST
/// (404 ↔ NOT_FOUND, 400 ↔ INVALID_ARGUMENT, 409 ↔ ALREADY_EXISTS / FAILED_PRECONDITION / ABORTED).
/// Невідомий виняток мапер не знає — interceptor поверне INTERNAL без внутрішніх подробиць.
/// </summary>
public sealed class CatalogGrpcExceptionMapper : IGrpcExceptionMapper
{
    public Status? Map(Exception exception) => exception switch
    {
        EntityNotFoundException notFound => new Status(StatusCode.NotFound, notFound.Message),
        ValidationException validation => new Status(StatusCode.InvalidArgument,
            string.Join("; ", validation.Errors.SelectMany(e => e.Value.Select(message => $"{e.Key}: {message}")))),
        FluentValidationException fluent => new Status(StatusCode.InvalidArgument,
            string.Join("; ", fluent.Errors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}"))),
        // Дубль унікального значення (slug, назва навички) — ресурс уже існує; інші конфлікти (конкурентне
        // оновлення, пов'язані дані) — операцію можна повторити на свіжих даних.
        ConflictException { ErrorCode: "slug_taken" or "skill_exists" or "duplicate_key" } conflict =>
            new Status(StatusCode.AlreadyExists, conflict.Message),
        ConflictException conflict => new Status(StatusCode.Aborted, conflict.Message),
        DomainException domain => new Status(StatusCode.FailedPrecondition, domain.Message),
        _ => null,
    };
}
