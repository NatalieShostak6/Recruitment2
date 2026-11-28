using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

namespace TalentProfiles.Infrastructure.Persistence.Serializers;

/// <summary>
/// <see cref="ContactInfo"/> ↔ <c>contact: { phone?, city?, links?: { linkedin: "...", github: "..." } }</c>.
/// Відсутні частини не пишуться зовсім (ні <c>null</c>, ні порожнього <c>links: {}</c>), тож документ має ту саму
/// форму, що й у Лаб. 01. Читання йде через конструктор Value Object, тому працює і його валідація.
/// </summary>
public sealed class ContactInfoSerializer : ClassSerializerBase<ContactInfo>
{
    private const string Phone = "phone";
    private const string City = "city";
    private const string Links = "links";

    protected override void SerializeValue(BsonSerializationContext context, BsonSerializationArgs args, ContactInfo value)
    {
        var document = new BsonDocument();
        if (value.Phone is not null)
        {
            document[Phone] = value.Phone;
        }

        if (value.City is not null)
        {
            document[City] = value.City;
        }

        if (value.Links.Count > 0)
        {
            document[Links] = new BsonDocument(value.Links.Select(l => new BsonElement(l.Key, l.Value)));
        }

        BsonDocumentSerializer.Instance.Serialize(context, document);
    }

    protected override ContactInfo DeserializeValue(BsonDeserializationContext context, BsonDeserializationArgs args)
    {
        var document = BsonDocumentSerializer.Instance.Deserialize(context);
        var links = document.TryGetValue(Links, out var linksValue) && linksValue.IsBsonDocument
            ? linksValue.AsBsonDocument.Elements
                .Where(e => e.Value.IsString)
                .ToDictionary(e => e.Name, e => e.Value.AsString)
            : null;

        return new ContactInfo(
            document.TryGetValue(Phone, out var phone) && phone.IsString ? phone.AsString : null,
            document.TryGetValue(City, out var city) && city.IsString ? city.AsString : null,
            links);
    }
}
