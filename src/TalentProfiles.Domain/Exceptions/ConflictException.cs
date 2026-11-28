namespace TalentProfiles.Domain.Exceptions;

/// <summary>
/// Операція суперечить поточному стану даних: документ змінив хтось інший (конфлікт версій),
/// або видалення заборонене через пов'язані дані. API повертає 409.
/// </summary>
public class ConflictException(string message, string? errorCode = null) : Exception(message)
{
    public const string VersionConflict = "version_conflict";

    /// <summary>Машинозчитуваний код (наприклад, <see cref="VersionConflict"/>) — потрапляє в ProblemDetails.</summary>
    public string? ErrorCode { get; } = errorCode;
}
