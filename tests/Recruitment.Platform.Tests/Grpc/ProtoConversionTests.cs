using Recruitment.Grpc.Common;
using Recruitment.ServiceDefaults.Grpc;

namespace Recruitment.Platform.Tests.Grpc;

/// <summary>Спільні типи контрактів (common.proto): гроші без втрати точності, дати, назви методів.</summary>
public sealed class ProtoConversionTests
{
    [Theory]
    [InlineData("5200.50", 5200, 500_000_000)]
    [InlineData("-1.25", -1, -250_000_000)]
    [InlineData("0.000000001", 0, 1)]
    [InlineData("79228162514.264337593", 79_228_162_514, 264_337_593)]
    public void Decimal_round_trips_exactly(string text, long units, int nanos)
    {
        var value = decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        var proto = DecimalValue.FromDecimal(value);

        Assert.Equal((units, nanos), (proto.Units, proto.Nanos));
        Assert.Equal(value, proto.ToDecimal());
        // Для порівняння: double уже не тримає цю точність.
        Assert.True(text.Length < 15 || (decimal)(double)value != value);
    }

    [Fact]
    public void Sql_dates_without_kind_are_treated_as_utc()
    {
        var fromSql = new DateTime(2026, 11, 28, 21, 31, 44, DateTimeKind.Unspecified);

        var timestamp = ProtoTime.ToTimestamp(fromSql);

        Assert.Equal(DateTime.SpecifyKind(fromSql, DateTimeKind.Utc), timestamp.ToDateTime());
        Assert.Null(ProtoTime.ToTimestamp((DateTime?)null));
        Assert.Equal(new DateOnly(2027, 1, 15), DateValue.FromDateOnly(new DateOnly(2027, 1, 15)).ToDateOnly());
    }

    [Fact]
    public void Full_method_name_is_split_into_service_and_method()
    {
        var name = GrpcMethodName.Parse("/catalog.CatalogService/GetVacancy");

        Assert.Equal(("catalog.CatalogService", "GetVacancy"), (name.Service, name.Method));
        Assert.Equal("catalog.CatalogService/GetVacancy", name.ToString());
    }
}
