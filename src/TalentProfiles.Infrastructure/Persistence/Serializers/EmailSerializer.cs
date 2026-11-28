using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

namespace TalentProfiles.Infrastructure.Persistence.Serializers;

/// <summary>
/// Value Object <see cref="Email"/> зберігається звичайним рядком (<c>candidateEmail: "a@b.com"</c>), як у Лаб. 01,
/// а не вкладеним документом <c>{ value: ... }</c>. Під час читання об'єкт створюється через конструктор,
/// тож некоректний email з БД не потрапить у домен непоміченим.
/// </summary>
public sealed class EmailSerializer : ClassSerializerBase<Email>
{
    protected override void SerializeValue(BsonSerializationContext context, BsonSerializationArgs args, Email value) =>
        context.Writer.WriteString(value.Value);

    protected override Email DeserializeValue(BsonDeserializationContext context, BsonDeserializationArgs args) =>
        new(context.Reader.ReadString());
}
