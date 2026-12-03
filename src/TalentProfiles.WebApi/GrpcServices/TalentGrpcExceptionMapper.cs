using Grpc.Core;
using MongoDB.Driver;
using Recruitment.ServiceDefaults.Grpc;
using TalentProfiles.Application.Common.Exceptions;
using TalentProfiles.Domain.Exceptions;
using ValidationException = FluentValidation.ValidationException;

namespace TalentProfiles.WebApi.GrpcServices;

/// <summary>
/// Винятки Talent Profiles → статуси gRPC (та сама таблиця, що й ProblemDetailsExceptionHandler для REST):
/// 400 ↔ INVALID_ARGUMENT, 404 ↔ NOT_FOUND, 409 ↔ ABORTED / ALREADY_EXISTS, 503 (MongoDB недоступна) ↔ UNAVAILABLE —
/// клієнт gRPC може повторити виклик пізніше.
/// </summary>
public sealed class TalentGrpcExceptionMapper : IGrpcExceptionMapper
{
    public Status? Map(Exception exception) => exception switch
    {
        ValidationException validation => new Status(StatusCode.InvalidArgument,
            string.Join("; ", validation.Errors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}"))),
        DomainException domain => new Status(StatusCode.InvalidArgument, domain.Message),
        NotFoundException notFound => new Status(StatusCode.NotFound, notFound.Message),
        ConflictException conflict => new Status(StatusCode.Aborted, conflict.Message),
        MongoWriteException { WriteError.Category: ServerErrorCategory.DuplicateKey } duplicate =>
            new Status(StatusCode.AlreadyExists, duplicate.WriteError.Message),
        MongoConnectionException or TimeoutException => new Status(StatusCode.Unavailable,
            "The database is temporarily unavailable."),
        _ => null,
    };
}
