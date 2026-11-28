using System.Collections;

namespace TalentProfiles.Application.Common.Mappings;

/// <summary>
/// Перетворює «невідомі» поля документа (гнучка схема) на значення, які однаково серіалізуються в JSON:
/// ObjectId → рядок, вкладені документи → словники, масиви → списки. Без цього ObjectId потрапив би у
/// відповідь як об'єкт із timestamp/machine/pid замість звичного рядка.
/// </summary>
public static class AdditionalDataConverter
{
    public static IReadOnlyDictionary<string, object?> ToPlain(IReadOnlyDictionary<string, object?> data) =>
        data.ToDictionary(pair => pair.Key, pair => ToPlainValue(pair.Value));

    public static object? ToPlainValue(object? value) => value switch
    {
        null => null,
        ObjectId id => id.ToString(),
        BsonValue { IsBsonNull: true } => null,
        string or bool or int or long or double or decimal or DateTime or Guid => value,
        IDictionary<string, object?> nested => nested.ToDictionary(p => p.Key, p => ToPlainValue(p.Value)),
        IEnumerable items => items.Cast<object?>().Select(ToPlainValue).ToList(),
        _ => value.ToString()
    };
}
