namespace VacancyCatalog.Domain.Exceptions;

/// <summary>
/// Порушено бізнес-правило самої сутності (від'ємна зарплата, повторна публікація, дубль навички).
/// API перетворює на 409 Conflict.
/// </summary>
public class DomainException(string message) : Exception(message);

/// <summary>Ресурс не знайдено → 404 Not Found.</summary>
public sealed class EntityNotFoundException(string entityName, object key)
    : Exception($"{entityName} with key '{key}' was not found.")
{
    public string EntityName { get; } = entityName;
    public object Key { get; } = key;
}

/// <summary>
/// Конфлікт зі станом бази: дубль унікального значення, конкурентне оновлення, операція заборонена
/// через пов'язані дані → 409 Conflict.
/// </summary>
public sealed class ConflictException(string message, string? errorCode = null, Exception? innerException = null)
    : Exception(message, innerException)
{
    /// <summary>Машинно-читаний код (наприклад, <c>slug_taken</c>).</summary>
    public string? ErrorCode { get; } = errorCode;
}

/// <summary>
/// Помилка вхідних даних, яку можна виявити лише з даними з БД (неіснуюча компанія, чужий відділ) → 400.
/// </summary>
public sealed class ValidationException : Exception
{
    public ValidationException(string field, string error)
        : this(new Dictionary<string, string[]> { [field] = [error] }) { }

    public ValidationException(IDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.") =>
        Errors = new Dictionary<string, string[]>(errors);

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}
