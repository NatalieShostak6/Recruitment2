namespace TalentProfiles.Infrastructure.Persistence;

/// <summary>
/// Секція <c>MongoDb</c> в appsettings.{Environment}.json. Пул з'єднань і таймаути задаються параметрами
/// рядка підключення (<c>maxPoolSize</c>, <c>serverSelectionTimeoutMS</c>).
/// </summary>
public sealed class MongoDbOptions
{
    public const string SectionName = "MongoDb";

    /// <summary>Ім'я рядка підключення, яке передає Aspire (<c>ConnectionStrings__TalentProfilesDb</c>).</summary>
    public const string AspireConnectionName = "TalentProfilesDb";

    public string ConnectionString { get; set; } = "";
    public string DatabaseName { get; set; } = "";

    /// <summary>Створювати колекції з JSON Schema й індекси на старті.</summary>
    public bool InitializeDatabase { get; set; } = true;

    /// <summary>Наповнювати порожні колекції seed-даними на старті (ідемпотентно).</summary>
    public bool Seed { get; set; } = true;
}
