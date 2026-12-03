using Grpc.Core;
using Recruitment.Domain.Exceptions;
using Recruitment.ServiceDefaults.Grpc;

namespace Recruitment.Api.GrpcServices;

/// <summary>
/// Доменні винятки Hiring → статуси gRPC (та сама таблиця, що й DomainExceptionHandler для REST):
/// 404 ↔ NOT_FOUND, 400 ↔ INVALID_ARGUMENT, 409 ↔ ALREADY_EXISTS (дубль) / ABORTED (конкурентне оновлення) /
/// FAILED_PRECONDITION (недопустимий перехід статусу, закрита вакансія).
/// </summary>
public sealed class HiringGrpcExceptionMapper : IGrpcExceptionMapper
{
    public Status? Map(Exception exception) => exception switch
    {
        NotFoundException notFound => new Status(StatusCode.NotFound, notFound.Message),
        ValidationException validation => new Status(StatusCode.InvalidArgument,
            string.Join("; ", validation.Errors.SelectMany(e => e.Value.Select(message => $"{e.Key}: {message}")))),
        BusinessConflictException { ErrorCode: "duplicate_email" or "duplicate_application" } duplicate =>
            new Status(StatusCode.AlreadyExists, duplicate.Message),
        BusinessConflictException { ErrorCode: "concurrency_conflict" } concurrency =>
            new Status(StatusCode.Aborted, concurrency.Message),
        BusinessConflictException conflict => new Status(StatusCode.FailedPrecondition, conflict.Message),
        _ => null,
    };
}
