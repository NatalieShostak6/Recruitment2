using TalentProfiles.Domain.Exceptions;

namespace TalentProfiles.Domain.Common;

/// <summary>Короткі перевірки інваріантів; кожна кидає <see cref="DomainException"/>.</summary>
internal static class Guard
{
    public static string Required(string? value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException($"{name} is required.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new DomainException($"{name} must be at most {maxLength} characters.");
        }

        return trimmed;
    }

    public static string? Optional(string? value, string name, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : Required(value, name, maxLength);

    public static T InRange<T>(T value, T min, T max, string name) where T : IComparable<T>
    {
        if (value.CompareTo(min) < 0 || value.CompareTo(max) > 0)
        {
            throw new DomainException($"{name} must be between {min} and {max}.");
        }

        return value;
    }

    public static long Positive(long value, string name) =>
        value > 0 ? value : throw new DomainException($"{name} must be a positive number.");

    public static TEnum Defined<TEnum>(TEnum value, string name) where TEnum : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new DomainException($"{name} has an unknown value '{value}'.");
}
