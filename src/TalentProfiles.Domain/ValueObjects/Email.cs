using System.Text.RegularExpressions;
using TalentProfiles.Domain.Common;
using TalentProfiles.Domain.Exceptions;

namespace TalentProfiles.Domain.ValueObjects;

/// <summary>
/// Адреса електронної пошти. У документі — звичайний рядок <c>candidateEmail</c> (як у Лаб. 01);
/// перетворення «рядок ↔ Email» робить власний BSON-серіалізатор в Infrastructure.
/// Порівнюється без урахування регістру.
/// </summary>
public sealed partial class Email : ValueObject
{
    public const int MaxLength = 254;

    public string Value { get; }

    public Email(string value)
    {
        var trimmed = Guard.Required(value, "Email", MaxLength);
        if (!Pattern().IsMatch(trimmed))
        {
            throw new DomainException($"'{trimmed}' is not a valid email address.");
        }

        Value = trimmed;
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value.ToLowerInvariant();
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex Pattern();
}
