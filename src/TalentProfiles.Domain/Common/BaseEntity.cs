using MongoDB.Bson;

namespace TalentProfiles.Domain.Common;

/// <summary>
/// Базова сутність, адаптована під документ MongoDB.
/// <list type="bullet">
/// <item><c>Id</c> — <see cref="ObjectId"/>: генерується в застосунку, тож Id відомий ще до вставки
/// (з нього будується Location у відповіді 201).</item>
/// <item><c>Version</c> — лічильник для оптимістичної конкурентності: репозиторій замінює документ лише тоді,
/// коли версія в БД дорівнює очікуваній (див. <c>UpdateAsync</c> у Infrastructure).</item>
/// <item>Гнучка схема: поля документа, яких модель не знає (наприклад, <c>experience</c> чи <c>portfolio</c>
/// з резюме Лаб. 01), зберігаються в <see cref="AdditionalData"/>. Тому повна заміна документа
/// (<c>ReplaceOne</c>) не стирає їх.</item>
/// </list>
/// Жодних атрибутів BSON: як ці властивості лягають у документ, описує Infrastructure (BsonClassMap).
/// </summary>
public abstract class BaseEntity
{
    // Не readonly: десеріалізатор MongoDB записує сюди невідомі поля документа.
    private Dictionary<string, object?> _extraElements = new();

    public ObjectId Id { get; protected set; } = ObjectId.GenerateNewId();
    public DateTime CreatedAt { get; protected set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; protected set; }
    public int Version { get; protected set; }

    /// <summary>Поля документа поза моделлю (гнучка схема). Лише для читання: домен їх не змінює.</summary>
    public IReadOnlyDictionary<string, object?> AdditionalData => _extraElements;

    protected void Touch() => UpdatedAt = DateTime.UtcNow;

    /// <summary>Викликає репозиторій безпосередньо перед збереженням зміненого документа.</summary>
    public void BumpVersion() => Version++;
}
