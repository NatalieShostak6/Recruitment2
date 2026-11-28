using System.Reflection;
using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using TalentProfiles.Application.Common.Mappings;
using TalentProfiles.Application.InterviewNotes;
using TalentProfiles.Application.Resumes;
using TalentProfiles.Domain.Entities;
using TalentProfiles.Infrastructure.Persistence;
using TalentProfiles.Tests.Support;
using TalentProfiles.WebApi.Contracts;

namespace TalentProfiles.Tests.Unit;

/// <summary>AutoMapper (сутність → DTO, запит → команда) і BSON-мапінг (BsonClassMap) без бази даних.</summary>
public class MappingTests
{
    static MappingTests() => MongoMappings.Register();

    private static readonly IMapper Mapper = new MapperConfiguration(
        cfg => cfg.AddMaps(typeof(MappingProfile).Assembly, typeof(ApiMappingProfile).Assembly),
        NullLoggerFactory.Instance).CreateMapper();

    private static BsonArray SeedData(string file)
    {
        var assembly = typeof(MongoMappings).Assembly;
        using var stream = assembly.GetManifestResourceStream($"TalentProfiles.Infrastructure.Seeding.Data.{file}")!;
        return BsonSerializer.Deserialize<BsonArray>(new StreamReader(stream).ReadToEnd());
    }

    [Fact]
    public void AutoMapper_configuration_is_valid() =>
        new MapperConfiguration(cfg => cfg.AddMaps(typeof(MappingProfile).Assembly, typeof(ApiMappingProfile).Assembly),
            NullLoggerFactory.Instance).AssertConfigurationIsValid();

    [Fact]
    public void Entity_is_mapped_to_dto_with_string_ids_and_flattened_value_objects()
    {
        var note = TestData.Note();
        note.AddComment("Ірина", "Ок");

        var dto = Mapper.Map<InterviewNoteDto>(note);
        var summary = Mapper.Map<InterviewNoteSummaryDto>(note);

        Assert.Equal(note.Id.ToString(), dto.Id);
        Assert.Equal(note.ResumeId.ToString(), dto.ResumeId);
        Assert.Equal(8.5, dto.TotalScore);
        Assert.Equal(9, dto.Scores["technical"]);
        Assert.Equal("Тарас Гнатюк", dto.Interviewer.DisplayName);
        Assert.Equal("Ок", Assert.Single(dto.Comments).Text);
        Assert.Equal(("Тарас Гнатюк", 1), (summary.InterviewerName, summary.CommentsCount));
    }

    [Fact]
    public void Resume_document_has_lab01_shape_without_dotnet_internals()
    {
        var resume = TestData.Resume();
        resume.UpdateProfile("Name", null, null, null, null, tags: []); // прибрали email, заголовок, контакти, теги

        var doc = resume.ToBsonDocument();

        // Лише camelCase-поля з даними: без null (email, headline, contact) і без порожнього tags: [].
        Assert.Equal(
            ["_id", "candidateFullName", "candidateId", "createdAt", "skills", "source", "updatedAt", "version"],
            doc.Names.Order(StringComparer.Ordinal));
        Assert.Equal("Website", doc["source"].AsString);                        // enum → рядок
        Assert.Equal(BsonType.ObjectId, doc["_id"].BsonType);
        Assert.Equal(new BsonDocument { { "name", "C#" }, { "years", 3 }, { "level", "Advanced" } }, doc["skills"][0]);
        // Жодних внутрішніх полів .NET: _t (дискримінатор), _skills, _extraElements тощо.
        Assert.DoesNotContain(doc.Names, n => n.StartsWith('_') && n != "_id");
    }

    [Fact]
    public void Value_objects_are_stored_as_lab01_nested_documents()
    {
        var resumeDoc = TestData.Resume().ToBsonDocument();
        var noteDoc = TestData.Note().ToBsonDocument();

        Assert.Equal("test.candidate@example.com", resumeDoc["candidateEmail"].AsString); // Email → рядок
        Assert.Equal(BsonDocument.Parse("{ phone: '+380501234567', city: 'Kyiv', links: { github: 'https://github.com/test' } }"),
            resumeDoc["contact"]);
        Assert.Equal(BsonDocument.Parse("{ userId: 'u-101', displayName: 'Тарас Гнатюк', role: 'Tech Lead' }"),
            noteDoc["interviewer"]);
        Assert.Equal(BsonDocument.Parse("{ communication: 8.0, technical: 9.0, total: 8.5 }"), noteDoc["scores"]);
        Assert.Equal(new BsonArray(), noteDoc["comments"]);
    }

    [Theory]
    [InlineData("resumes.json")]
    [InlineData("interviewNotes.json")]
    public void Every_lab01_document_survives_a_round_trip_through_the_domain_model(string file)
    {
        foreach (var original in SeedData(file).Select(v => v.AsBsonDocument))
        {
            BaseEntityRoundTrip(file, original, out var restored);

            // Ті самі поля (плюс version) і ті самі значення, зокрема секції, яких модель не знає.
            Assert.Equal(original.Names.Append("version").Order(StringComparer.Ordinal),
                restored.Names.Order(StringComparer.Ordinal));
            foreach (var element in original.Elements.Where(e => e.Name != "scores"))
            {
                Assert.True(BsonEquivalent(element.Value, restored[element.Name]),
                    $"{original["_id"]}: field '{element.Name}' changed: {element.Value} -> {restored[element.Name]}");
            }
        }
    }

    [Fact]
    public void Unknown_sections_are_available_to_the_application_as_plain_values()
    {
        var olena = BsonSerializer.Deserialize<Resume>(SeedData("resumes.json")[0].AsBsonDocument);

        var dto = Mapper.Map<ResumeDto>(olena);

        Assert.Contains("experience", dto.AdditionalSections.Keys);
        var assessment = Assert.IsAssignableFrom<IDictionary<string, object?>>(dto.AdditionalSections["latestAssessment"]);
        Assert.Equal("650000000000000000003001", assessment["assessmentId"]); // ObjectId → рядок для JSON
    }

    private static void BaseEntityRoundTrip(string file, BsonDocument original, out BsonDocument restored) =>
        restored = file.StartsWith("resumes", StringComparison.Ordinal)
            ? BsonSerializer.Deserialize<Resume>(original).ToBsonDocument()
            : BsonSerializer.Deserialize<InterviewNote>(original).ToBsonDocument();

    /// <summary>Рівність з точністю до числового типу (1 і 1L, 9 і 9.0) та порядку полів у вкладених документах.</summary>
    private static bool BsonEquivalent(BsonValue a, BsonValue b) => (a, b) switch
    {
        _ when a.IsNumeric && b.IsNumeric => a.ToDouble().Equals(b.ToDouble()),
        (BsonDocument x, BsonDocument y) => x.ElementCount == y.ElementCount
                                            && x.All(e => y.Contains(e.Name) && BsonEquivalent(e.Value, y[e.Name])),
        (BsonArray x, BsonArray y) => x.Count == y.Count && x.Zip(y).All(p => BsonEquivalent(p.First, p.Second)),
        _ => a.Equals(b)
    };
}
