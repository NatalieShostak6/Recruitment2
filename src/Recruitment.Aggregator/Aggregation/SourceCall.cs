namespace Recruitment.Aggregator.Aggregation;

public enum SourceState
{
    Ok,
    NotFound,
    Unavailable,
    Skipped,
}

/// <summary>Результат одного виклику сервісу без типу даних — для збору попереджень.</summary>
public interface ISourceCall
{
    string Service { get; }
    string Resource { get; }
    SourceState State { get; }
    string? Error { get; }
}

/// <summary>
/// Результат одного виклику: дані (або їх відсутність) + стан + тривалість. Кожна гілка Task.WhenAll повертає
/// власний результат — спільний змінюваний список попереджень (і lock) не потрібен.
/// </summary>
public sealed record SourceCall<T>(string Service, string Resource, SourceState State, T? Value, long ElapsedMs,
    string? Error, string? Transport = null, string? Cache = null) : ISourceCall where T : class
{
    public static SourceCall<T> Skip(string service, string resource, string reason) =>
        new(service, resource, SourceState.Skipped, null, 0, reason);

    public SourceStatusDto ToStatus() => new(Service, Resource, State switch
    {
        SourceState.Ok => "ok",
        SourceState.NotFound => "not-found",
        SourceState.Unavailable => "unavailable",
        _ => "skipped",
    }, ElapsedMs, Error, Transport, Cache);
}

/// <summary>Сервіс, без якого відповідь неможлива (наприклад, recruitment-api для картки заявки), недоступний → 503.</summary>
public sealed class UpstreamUnavailableException(string service, string? reason)
    : Exception($"{service} is unavailable ({reason ?? "no details"}).")
{
    public string Service { get; } = service;
}
