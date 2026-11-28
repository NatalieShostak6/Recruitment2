using MongoDB.Bson.Serialization;
using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Application.Common.Models;
using TalentProfiles.Application.InterviewNotes;

namespace TalentProfiles.Infrastructure.Persistence.Queries;

/// <summary>Сторона читання для нотаток співбесід: проєкції та aggregation pipeline.</summary>
internal sealed class InterviewNoteQueries(MongoDbContext context, IMapper mapper) : IInterviewNoteQueries
{
    private static readonly FilterDefinitionBuilder<BsonDocument> Filter = Builders<BsonDocument>.Filter;

    // Проєкція у форму InterviewNoteSummaryDto: масив comments не передається, лише його довжина ($size).
    private static readonly BsonDocument SummaryProjection = new()
    {
        { "_id", new BsonDocument("$toString", "$_id") }, // Id у DTO ↔ _id; ObjectId → рядок
        { "applicationId", 1 },
        { "resumeId", new BsonDocument("$toString", "$resumeId") },
        { "vacancyTitle", 1 },
        { "round", 1 },
        { "stage", 1 },
        { "interviewerName", "$interviewer.displayName" },
        { "totalScore", "$scores.total" },
        { "recommendation", 1 },
        { "commentsCount", new BsonDocument("$size", new BsonDocument("$ifNull", new BsonArray { "$comments", new BsonArray() })) },
        { "createdAt", 1 },
        { "version", new BsonDocument("$ifNull", new BsonArray { "$version", 0 }) }
    };

    private IMongoCollection<BsonDocument> Notes => context.Raw(MongoDbContext.InterviewNotesCollection);

    public async Task<InterviewNoteDto?> GetByIdAsync(ObjectId id, CancellationToken ct)
    {
        var note = await context.InterviewNotes.Find(n => n.Id == id).FirstOrDefaultAsync(ct);
        return note is null ? null : mapper.Map<InterviewNoteDto>(note);
    }

    /// <summary>
    /// Один прохід по колекції: $match → $facet { items: $sort/$skip/$limit/$project, total: $count }.
    /// Тож сторінка й загальна кількість рахуються в MongoDB одним запитом, за тим самим фільтром.
    /// </summary>
    public async Task<PagedResult<InterviewNoteSummaryDto>> GetListAsync(InterviewNoteListFilter filter, int page,
        int pageSize, CancellationToken ct)
    {
        var facet = new BsonDocument("$facet", new BsonDocument
        {
            {
                "items", new BsonArray
                {
                    new BsonDocument("$sort", new BsonDocument { { "createdAt", -1 }, { "_id", -1 } }),
                    new BsonDocument("$skip", (page - 1) * pageSize),
                    new BsonDocument("$limit", pageSize),
                    new BsonDocument("$project", SummaryProjection)
                }
            },
            { "total", new BsonArray { new BsonDocument("$count", "count") } }
        });

        var result = await Notes.Aggregate()
            .Match(BuildFilter(filter))
            .AppendStage<BsonDocument>(facet)
            .FirstAsync(ct);

        var items = result["items"].AsBsonArray
            .Select(d => BsonSerializer.Deserialize<InterviewNoteSummaryDto>(d.AsBsonDocument))
            .ToList();
        var total = result["total"].AsBsonArray.FirstOrDefault()?["count"].ToInt64() ?? 0;

        return new PagedResult<InterviewNoteSummaryDto>(items, page, pageSize, total);
    }

    /// <summary>Аналог запиту [7] з Лаб. 01: $group за вакансією, середній total і всі рекомендації.</summary>
    public async Task<IReadOnlyList<VacancyInterviewStatsDto>> GetVacancyStatsAsync(CancellationToken ct)
    {
        var rows = await Notes.Aggregate()
            .Group(new BsonDocument
            {
                { "_id", new BsonDocument { { "vacancyId", "$vacancyId" }, { "vacancyTitle", "$vacancyTitle" } } },
                { "rounds", new BsonDocument("$sum", 1) },
                { "avgTotal", new BsonDocument("$avg", "$scores.total") },
                { "recommendations", new BsonDocument("$push", "$recommendation") }
            })
            .Sort(new BsonDocument { { "avgTotal", -1 }, { "_id.vacancyId", 1 } })
            .ToListAsync(ct);

        return rows.Select(r => new VacancyInterviewStatsDto(
                r["_id"]["vacancyId"].ToInt64(),
                r["_id"]["vacancyTitle"].AsString,
                r["rounds"].ToInt32(),
                r["avgTotal"].IsBsonNull ? 0 : Math.Round(r["avgTotal"].ToDouble(), 2),
                r["recommendations"].AsBsonArray
                    .GroupBy(v => v.AsString)
                    .OrderBy(g => g.Key, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.Count())))
            .ToList();
    }

    private static FilterDefinition<BsonDocument> BuildFilter(InterviewNoteListFilter filter)
    {
        var match = Filter.Empty;
        if (filter.ResumeId is not null)
        {
            match &= Filter.Eq("resumeId", ObjectId.Parse(filter.ResumeId)); // ix_notes_resume_createdAt
        }

        if (filter.ApplicationId is not null)
        {
            match &= Filter.Eq("applicationId", filter.ApplicationId.Value); // ux_notes_application_round
        }

        if (filter.VacancyId is not null)
        {
            match &= Filter.Eq("vacancyId", filter.VacancyId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.InterviewerId))
        {
            match &= Filter.Eq("interviewer.userId", filter.InterviewerId); // ix_notes_interviewer
        }

        if (filter.Recommendation is not null)
        {
            match &= Filter.Eq("recommendation", filter.Recommendation.Value.ToString());
        }

        return match;
    }
}
