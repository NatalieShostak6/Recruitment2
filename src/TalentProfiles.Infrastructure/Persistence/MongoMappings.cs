using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using TalentProfiles.Domain.Common;
using TalentProfiles.Infrastructure.Persistence.Serializers;

namespace TalentProfiles.Infrastructure.Persistence;

/// <summary>
/// BSON-мапінг доменної моделі. Доменні класи не мають жодного BSON-атрибута: ЯК сутність лягає в документ,
/// описано тільки тут. Реєструється один раз під час старту, до першого звернення до БД.
/// <list type="bullet">
/// <item>Конвенції: camelCase для імен полів (як у документах Лаб. 01), enum — рядками, null-поля не пишуться.</item>
/// <item>Приватні поля-колекції (<c>_skills</c>, <c>_comments</c>) мапляться на масиви <c>skills</c>, <c>comments</c>.</item>
/// <item>Value Objects створюються через конструктор (MapCreator), тож їхні інваріанти діють і при читанні.</item>
/// <item>Невідомі поля документа (гнучка схема) потрапляють в extra elements, а не губляться.</item>
/// </list>
/// </summary>
public static class MongoMappings
{
    private const string ConventionsName = "TalentProfiles";
    private static readonly Lock Sync = new();
    private static bool _registered;

    public static void Register()
    {
        lock (Sync)
        {
            if (_registered)
            {
                return; // BsonClassMap глобальний на процес: повторна реєстрація кинула б виняток
            }

            RegisterConventions();
            RegisterSerializers();
            RegisterClassMaps();
            _registered = true;
        }
    }

    private static void RegisterConventions()
    {
        var pack = new ConventionPack
        {
            new CamelCaseElementNameConvention(),
            new EnumRepresentationConvention(BsonType.String),
            new IgnoreIfNullConvention(true),
            new IgnoreExtraElementsConvention(true)
        };

        // Лише для наших типів (домен і DTO читальних запитів), щоб не змінювати поведінку чужих класів у процесі.
        ConventionRegistry.Register(ConventionsName, pack,
            type => type.FullName?.StartsWith("TalentProfiles.", StringComparison.Ordinal) == true);
    }

    private static void RegisterSerializers()
    {
        BsonSerializer.RegisterSerializer(new EmailSerializer());
        BsonSerializer.RegisterSerializer(new ContactInfoSerializer());
        BsonSerializer.RegisterSerializer(new InterviewScoresSerializer());
    }

    private static void RegisterClassMaps()
    {
        BsonClassMap.TryRegisterClassMap<BaseEntity>(cm =>
        {
            cm.AutoMap();                                       // createdAt, updatedAt, version (protected set)
            cm.UnmapMember(e => e.AdditionalData);              // read-only «вікно» на extra elements
            cm.MapIdMember(e => e.Id);                          // Id → _id (ObjectId)
            cm.MapExtraElementsField("_extraElements");         // гнучка схема: невідомі поля зберігаються
        });

        BsonClassMap.TryRegisterClassMap<Resume>(cm =>
        {
            cm.AutoMap();                                       // candidateId, candidateFullName, source, headline …
            UseParameterlessConstructor(cm);
            cm.UnmapMember(r => r.Skills);                      // публічні read-only колекції — лише «вікна»
            cm.UnmapMember(r => r.Tags);                        // на приватні поля, зберігаються самі поля
            cm.MapField("_skills").SetElementName("skills");    // приватне поле → вкладений масив
            cm.MapField("_tags").SetElementName("tags")
                .SetShouldSerializeMethod(r => ((Resume)r).Tags.Count > 0); // як у Лаб. 01: без порожнього tags: []
        });

        BsonClassMap.TryRegisterClassMap<InterviewNote>(cm =>
        {
            cm.AutoMap();                                       // applicationId, resumeId, vacancyTitle, round …
            UseParameterlessConstructor(cm);
            cm.UnmapMember(n => n.Comments);
            cm.MapField("_comments").SetElementName("comments"); // приватне поле → вкладений масив
        });

        // Незмінні Value Objects: без setter-ів, тому десеріалізуються лише через конструктор.
        // Необов'язкові поля мають default null: у Лаб. 01 є навички без years і level (гнучка схема).
        BsonClassMap.TryRegisterClassMap<Skill>(cm =>
        {
            cm.AutoMap();
            cm.GetMemberMap(s => s.Years).SetDefaultValue((object?)null);
            cm.GetMemberMap(s => s.Level).SetDefaultValue((object?)null);
            cm.MapCreator(s => new Skill(s.Name, s.Years, s.Level));
        });

        BsonClassMap.TryRegisterClassMap<Interviewer>(cm =>
        {
            cm.AutoMap();
            cm.GetMemberMap(i => i.Role).SetDefaultValue((object?)null);
            cm.MapCreator(i => new Interviewer(i.UserId, i.DisplayName, i.Role));
        });

        BsonClassMap.TryRegisterClassMap<Comment>(cm =>
        {
            cm.AutoMap();
            cm.MapCreator(c => new Comment(c.Author, c.Text, c.CreatedAt));
        });
    }

    /// <summary>
    /// Агрегат має лише приватні setter-и, тому AutoMap вважає його незмінним і хоче створювати через публічний
    /// конструктор з бізнес-валідацією. Але документ у БД — це вже прийнятий стан, тож відновлюємо його через
    /// приватний конструктор без параметрів (він для цього й існує), а поля заповнюємо напряму.
    /// </summary>
    private static void UseParameterlessConstructor<T>(BsonClassMap<T> cm)
    {
        foreach (var constructor in typeof(T).GetConstructors())
        {
            cm.UnmapConstructor(constructor);
        }
    }
}
