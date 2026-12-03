using Google.Protobuf.WellKnownTypes;

namespace Recruitment.Grpc.Common;

// Перетворення між типами .NET і спільними типами контрактів (common.proto). Згенеровані класи — partial, тож
// конвертери живуть поруч із ними й однакові для сервісів (сервер) і Aggregator (клієнт).

public sealed partial class DecimalValue
{
    private const decimal NanoFactor = 1_000_000_000m;

    /// <summary>Точне подання decimal: ціла частина + мільярдні частки (обидві з тим самим знаком).</summary>
    public static DecimalValue FromDecimal(decimal value)
    {
        var units = decimal.Truncate(value);
        return new DecimalValue
        {
            Units = (long)units,
            Nanos = (int)decimal.Round((value - units) * NanoFactor),
        };
    }

    public static DecimalValue? FromDecimal(decimal? value) => value is { } v ? FromDecimal(v) : null;

    public decimal ToDecimal() => Units + Nanos / NanoFactor;
}

public sealed partial class DateValue
{
    public static DateValue FromDateOnly(DateOnly date) => new() { Year = date.Year, Month = date.Month, Day = date.Day };

    public DateOnly ToDateOnly() => new(Year, Month, Day);
}

/// <summary>DateTime ↔ google.protobuf.Timestamp.</summary>
public static class ProtoTime
{
    /// <summary>
    /// Timestamp приймає лише UTC. Дати з SQL Server приходять із Kind = Unspecified (у базах вони зберігаються в UTC,
    /// SYSUTCDATETIME()) — їх вважаємо UTC, а не перераховуємо з локального часу сервера.
    /// </summary>
    public static Timestamp ToTimestamp(DateTime value) => Timestamp.FromDateTime(value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    });

    public static Timestamp? ToTimestamp(DateTime? value) => value is { } v ? ToTimestamp(v) : null;

    public static DateTime? ToDateTime(Timestamp? value) => value?.ToDateTime();
}

/// <summary>
/// Enum контрактів ↔ рядкові значення сервісів. У proto нульове значення — UNSPECIFIED, а решта мають префікс, який
/// генератор C# прибирає: APPLICATION_STATUS_APPLIED → <c>ApplicationStatus.Applied</c>, тож зіставлення за іменем
/// дає той самий рядок, що й REST ("Applied", "LinkedIn").
/// </summary>
public static class ProtoEnum
{
    /// <summary><c>"Applied"</c> → <c>ApplicationStatus.Applied</c>; <c>null</c> або порожній рядок → UNSPECIFIED.</summary>
    public static TEnum Parse<TEnum>(string? value) where TEnum : struct, System.Enum =>
        string.IsNullOrEmpty(value) ? default : System.Enum.Parse<TEnum>(value, ignoreCase: true);

    /// <summary><c>ApplicationStatus.Applied</c> → <c>"Applied"</c>; UNSPECIFIED → <c>null</c> («не задано»).</summary>
    public static string? Name<TEnum>(TEnum value) where TEnum : struct, System.Enum =>
        System.Convert.ToInt64(value) == 0 ? null : value.ToString();
}
