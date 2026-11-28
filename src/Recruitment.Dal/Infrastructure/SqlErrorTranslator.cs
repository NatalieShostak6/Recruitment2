using Microsoft.Data.SqlClient;
using Recruitment.Domain.Exceptions;

namespace Recruitment.Dal.Infrastructure;

/// <summary>
/// Перетворює SqlException на доменні винятки. Коди 500xx — це керовані помилки
/// збережуваних процедур Лаб. 01 (THROW), 2601/2627 — порушення UNIQUE.
/// Решта помилок (мережа, таймаут, синтаксис) не транслюються і стають 500.
/// </summary>
public static class SqlErrorTranslator
{
    // Коди з procedures.sql (Лаб. 01)
    public const int ApplicationNotFound = 50001;
    public const int TransitionNotAllowed = 50002;
    public const int HireWithoutAcceptedOffer = 50003;
    public const int OfferWrongStage = 50004;
    public const int OfferAlreadyExists = 50005;
    public const int VacancyMissing = 50011;
    public const int VacancyClosed = 50012;
    public const int DuplicateApplication = 50013;
    public const int CandidateNotFound = 50014;

    // Системні коди SQL Server
    public const int UniqueIndexViolation = 2601;
    public const int UniqueConstraintViolation = 2627;
    public const int ConstraintViolation = 547;

    public static bool TryTranslate(SqlException exception, out DomainException? domainException)
    {
        domainException = null;

        // У пакеті може бути кілька помилок (наприклад, 50002 і 266) — беремо першу «нашу».
        foreach (SqlError error in exception.Errors)
        {
            domainException = Translate(error, exception);
            if (domainException is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static DomainException? Translate(SqlError error, SqlException exception) => error.Number switch
    {
        ApplicationNotFound or CandidateNotFound or VacancyMissing
            => new NotFoundException(error.Message, exception),

        TransitionNotAllowed or HireWithoutAcceptedOffer or OfferWrongStage or OfferAlreadyExists
            or VacancyClosed or DuplicateApplication
            => new BusinessConflictException(error.Message, error.Number.ToString(), exception),

        // Не повертаємо клієнту текст SQL Server: він містить імена індексів і значення ключа (PII).
        UniqueIndexViolation or UniqueConstraintViolation
            => new BusinessConflictException("A record with the same unique key already exists.",
                   error.Number.ToString(), exception),

        ConstraintViolation
            => new BusinessConflictException("The operation violates a data integrity constraint.",
                   error.Number.ToString(), exception),

        _ => null
    };
}
