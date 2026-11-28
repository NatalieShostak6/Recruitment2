using TalentProfiles.Domain.Common;

namespace TalentProfiles.Domain.ValueObjects;

/// <summary>
/// Автор нотатки — вкладений документ <c>interviewer: { userId, displayName, role }</c> з Лаб. 01.
/// Аналог Value Object <c>Author</c> з методички: знімок «хто писав» на момент запису.
/// </summary>
public sealed class Interviewer : ValueObject
{
    public string UserId { get; }
    public string DisplayName { get; }
    public string? Role { get; }

    public Interviewer(string userId, string displayName, string? role = null)
    {
        UserId = Guard.Required(userId, "Interviewer userId", 50);
        DisplayName = Guard.Required(displayName, "Interviewer displayName", 100);
        Role = Guard.Optional(role, "Interviewer role", 100);
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return UserId;
        yield return DisplayName;
        yield return Role;
    }
}
