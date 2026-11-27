namespace Recruitment.Domain.Exceptions;

/// <summary>Базовий клас доменних винятків. API перетворює їх на HTTP-статуси (400/404/409).</summary>
public abstract class DomainException : Exception
{
    protected DomainException(string message, Exception? innerException = null)
        : base(message, innerException) { }
}

/// <summary>Ресурс не знайдено → 404.</summary>
public sealed class NotFoundException : DomainException
{
    public NotFoundException(string entityName, object key, Exception? innerException = null)
        : base($"{entityName} with key '{key}' was not found.", innerException)
    {
        EntityName = entityName;
        Key = key;
    }

    /// <summary>Конструктор для повідомлень, що прийшли з БД (THROW 50001 тощо).</summary>
    public NotFoundException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
        EntityName = "Resource";
    }

    public string EntityName { get; }
    public object? Key { get; }
}

/// <summary>Порушення бізнес-правила / конфлікт стану (недопустимий перехід, дубль, конкурентне оновлення) → 409.</summary>
public sealed class BusinessConflictException : DomainException
{
    public BusinessConflictException(string message, string? errorCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }

    /// <summary>Машинно-читаний код (наприклад, номер помилки THROW 50002).</summary>
    public string? ErrorCode { get; }
}

/// <summary>Помилка валідації, яку можна перевірити лише в сервісі (з даними з БД) → 400.</summary>
public sealed class ValidationException : DomainException
{
    public ValidationException(string field, string error)
        : this(new Dictionary<string, string[]> { [field] = [error] }) { }

    public ValidationException(IDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
    {
        Errors = new Dictionary<string, string[]>(errors);
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}
