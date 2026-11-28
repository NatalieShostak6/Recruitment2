using System.Text.RegularExpressions;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Domain.Common;

/// <summary>Перевірки інваріантів сутностей. Порушення → <see cref="DomainException"/>.</summary>
internal static partial class Guard
{
    public static string Text(string? value, string name, int maxLength)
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

    public static string? OptionalText(string? value, string name, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : Text(value, name, maxLength);

    /// <summary>Slug — частина URL: малі латинські літери, цифри, дефіс; без пробілів (CK_*_Slug).</summary>
    public static string Slug(string? value, int maxLength)
    {
        var slug = Text(value, "Slug", maxLength);
        if (!SlugPattern().IsMatch(slug))
        {
            throw new DomainException("Slug may contain only lowercase latin letters, digits and '-'.");
        }

        return slug;
    }

    public static void Positive(long value, string name)
    {
        if (value <= 0)
        {
            throw new DomainException($"{name} must be positive.");
        }
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    public static partial Regex SlugPattern();
}
