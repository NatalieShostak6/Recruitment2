using System.Text.RegularExpressions;
using FluentValidation;
using FluentValidation.Results;

namespace TalentProfiles.WebApi.Http;

/// <summary>
/// ETag = версія документа MongoDB у лапках (<c>"3"</c>). GET віддає її в заголовку ETag. PUT, POST на
/// підресурс і DELETE можуть передати її в If-Match: тоді зміна застосується лише до цієї версії,
/// а інакше буде 409. Без If-Match діє лише захист від гонки всередині запиту (фільтр за version у репозиторії).
/// </summary>
internal static partial class ETags
{
    public const string IfMatchHeader = "If-Match";

    public static string Format(int version) => $"\"{version}\"";

    /// <summary>null — заголовка немає або <c>*</c> (будь-яка версія). Некоректне значення — 400.</summary>
    public static int? ParseIfMatch(string? ifMatch)
    {
        if (string.IsNullOrWhiteSpace(ifMatch) || ifMatch.Trim() == "*")
        {
            return null;
        }

        var match = Pattern().Match(ifMatch.Trim());
        if (match.Success && int.TryParse(match.Groups["version"].Value, out var version))
        {
            return version;
        }

        throw new ValidationException([
            new ValidationFailure(IfMatchHeader, "If-Match must be an ETag returned by GET, e.g. \"3\".")
        ]);
    }

    // Приймаємо і слабкий W/"3", і без лапок — клієнти бувають різні.
    [GeneratedRegex("""^(W/)?"?(?<version>\d{1,9})"?$""")]
    private static partial Regex Pattern();
}
