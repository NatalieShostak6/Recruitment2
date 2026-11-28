using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

namespace TalentProfiles.Infrastructure.Persistence.Serializers;

/// <summary>
/// <see cref="InterviewScores"/> ↔ <c>scores: { technical: 9, communication: 8, total: 8.7 }</c> (структура Лаб. 01).
/// Критерії — довільні поля документа, тому звичайний мапінг властивостей не підходить. <c>total</c> пишеться
/// для запитів і агрегацій (<c>$avg: "$scores.total"</c>), а під час читання ігнорується: його обчислює Value Object.
/// </summary>
public sealed class InterviewScoresSerializer : ClassSerializerBase<InterviewScores>
{
    protected override void SerializeValue(BsonSerializationContext context, BsonSerializationArgs args, InterviewScores value)
    {
        var writer = context.Writer;
        writer.WriteStartDocument();
        foreach (var (criterion, score) in value.Criteria)
        {
            writer.WriteName(criterion);
            writer.WriteDouble(score);
        }

        writer.WriteName(InterviewScores.TotalField);
        writer.WriteDouble(value.Total);
        writer.WriteEndDocument();
    }

    protected override InterviewScores DeserializeValue(BsonDeserializationContext context, BsonDeserializationArgs args)
    {
        var document = BsonDocumentSerializer.Instance.Deserialize(context);
        var criteria = document.Elements
            .Where(e => e.Name != InterviewScores.TotalField && e.Value.IsNumeric)
            .ToDictionary(e => e.Name, e => e.Value.ToDouble());

        return new InterviewScores(criteria);
    }
}
