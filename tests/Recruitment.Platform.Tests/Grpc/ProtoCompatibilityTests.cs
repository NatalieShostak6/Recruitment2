using Google.Protobuf;
using VacancyCatalog.Grpc;

namespace Recruitment.Platform.Tests.Grpc;

/// <summary>
/// Чому номери полів у .proto не змінюють після публікації. По дроту йдуть не імена полів, а пари
/// «номер поля + тип кодування» → значення. Клієнт (Aggregator) зібраний зі старої версії catalog.proto; сервер —
/// з нової. Поле з номером, якого клієнт не знає, він мовчки пропускає (зберігає як unknown field), тож:
/// <list type="bullet">
/// <item>ДОДАТИ нове поле з новим номером — безпечно (старий клієнт його ігнорує);</item>
/// <item>ЗМІНИТИ номер (чи тип) наявного поля — клієнт отримує значення за замовчуванням (0, "") без жодної помилки:
/// ламаються дані, а не виклик. Тому видалені номери резервують (<c>reserved 5;</c>), а не використовують знову.</item>
/// </list>
/// </summary>
public sealed class ProtoCompatibilityTests
{
    [Fact]
    public void Field_added_by_a_newer_server_is_ignored_by_an_older_client()
    {
        var bytes = Append(Sample().ToByteArray(), output =>
        {
            output.WriteTag(19, WireFormat.WireType.LengthDelimited); // нове поле "string remote_policy = 19;"
            output.WriteString("Remote within EU");
        });

        var vacancy = Vacancy.Parser.ParseFrom(bytes);

        Assert.Equal(3, vacancy.Id);
        Assert.Equal("Senior .NET Developer", vacancy.Title);
    }

    [Fact]
    public void Renumbered_field_is_silently_lost_by_the_client()
    {
        // Сервер: "int64 id = 100;" замість "int64 id = 1;"
        var bytes = WithRenumberedId(Sample());
        var vacancy = Vacancy.Parser.ParseFrom(bytes);

        Assert.Equal(0, vacancy.Id);                              // значення за замовчуванням, не 3 — і без винятку
        Assert.Equal("Senior .NET Developer", vacancy.Title);    // решта полів на місці
        Assert.Equal(bytes, vacancy.ToByteArray()); // поле 100 збережене як невідоме й передається далі без змін
    }

    [Fact]
    public void Field_with_changed_type_is_silently_lost_by_the_client()
    {
        // Сервер: "int64 title = 2;" замість "string title = 2;" — той самий номер, інше кодування (varint).
        var sample = Sample();
        sample.Title = "";
        var bytes = Append(sample.ToByteArray(), output =>
        {
            output.WriteTag(2, WireFormat.WireType.Varint);
            output.WriteInt64(42);
        });

        var vacancy = Vacancy.Parser.ParseFrom(bytes);

        Assert.Equal("", vacancy.Title);
        Assert.Equal(3, vacancy.Id);
    }

    /// <summary>Повідомлення так, як його закодував би сервер, у якого поле id має номер 100.</summary>
    internal static byte[] WithRenumberedId(Vacancy vacancy)
    {
        var id = vacancy.Id;
        var withoutId = vacancy.Clone();
        withoutId.Id = 0; // нуль у proto3 не кодується — поля 1 у байтах немає
        return Append(withoutId.ToByteArray(), output =>
        {
            output.WriteTag(100, WireFormat.WireType.Varint);
            output.WriteInt64(id);
        });
    }

    private static byte[] Append(byte[] message, Action<CodedOutputStream> write)
    {
        using var stream = new MemoryStream();
        stream.Write(message);
        var output = new CodedOutputStream(stream);
        write(output);
        output.Flush();
        return stream.ToArray();
    }

    private static Vacancy Sample() => new() { Id = 3, Title = "Senior .NET Developer", IsOpen = true };
}
