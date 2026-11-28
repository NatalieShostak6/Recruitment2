using MongoDB.Bson.Serialization;
using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Application.Common.Models;
using TalentProfiles.Application.Resumes;

namespace TalentProfiles.Infrastructure.Persistence.Queries;

/// <summary>
/// Сторона читання для резюме. Списки й статистика будуються aggregation pipeline і проєкцією, тож
/// з MongoDB приходять лише потрібні поля, одразу у формі DTO. Фільтрація, сортування й пагінація
/// виконуються в базі, не в пам'яті.
/// </summary>
internal sealed class ResumeQueries(MongoDbContext context, IMapper mapper) : IResumeQueries
{
    private static readonly FilterDefinitionBuilder<BsonDocument> Filter = Builders<BsonDocument>.Filter;

    // $project одразу у форму ResumeSummaryDto: без experience/education/portfolio та інших важких секцій.
    private static readonly BsonDocument SummaryProjection = new()
    {
        // Властивість Id у DTO мапиться на _id (конвенція драйвера), тож ObjectId перетворюємо на рядок «на місці».
        { "_id", new BsonDocument("$toString", "$_id") },
        { "candidateId", 1 },
        { "candidateFullName", 1 },
        { "source", 1 },
        { "headline", 1 },
        { "skills", 1 },
        { "tags", new BsonDocument("$ifNull", new BsonArray { "$tags", new BsonArray() }) },
        { "updatedAt", 1 },
        { "version", new BsonDocument("$ifNull", new BsonArray { "$version", 0 }) }
    };

    private IMongoCollection<BsonDocument> Resumes => context.Raw(MongoDbContext.ResumesCollection);

    /// <summary>Картка резюме — це весь документ, тож читаємо сутність і мапимо AutoMapper-ом (з секціями поза моделлю).</summary>
    public async Task<ResumeDto?> GetByIdAsync(ObjectId id, CancellationToken ct)
    {
        var resume = await context.Resumes.Find(r => r.Id == id).FirstOrDefaultAsync(ct);
        return resume is null ? null : mapper.Map<ResumeDto>(resume);
    }

    public async Task<CursorPage<ResumeSummaryDto>> GetListAsync(ResumeListFilter filter, ObjectId? after, int limit,
        CancellationToken ct)
    {
        var match = BuildFilter(filter);
        if (after is not null)
        {
            match &= Filter.Lt("_id", after.Value); // курсор: усе, що створено раніше за останній отриманий документ
        }

        // Беремо на один документ більше: якщо він є, існує наступна сторінка.
        var page = await Resumes.Aggregate()
            .Match(match) // $match першим етапом — обов'язково для $text і щоб працювали індекси
            .Sort(Builders<BsonDocument>.Sort.Descending("_id")) // ObjectId зростає разом із часом створення
            .Limit(limit + 1)
            .Project(SummaryProjection)
            .ToListAsync(ct);

        var items = page.Take(limit).Select(d => BsonSerializer.Deserialize<ResumeSummaryDto>(d)).ToList();
        var nextCursor = page.Count > limit ? items[^1].Id : null;
        return new CursorPage<ResumeSummaryDto>(items, limit, nextCursor);
    }

    public async Task<IReadOnlyList<SkillStatDto>> GetTopSkillsAsync(int limit, CancellationToken ct)
    {
        var rows = await Resumes.Aggregate()
            .Unwind("skills")
            .Group(new BsonDocument
            {
                { "_id", "$skills.name" },
                { "candidates", new BsonDocument("$sum", 1) },
                { "averageYears", new BsonDocument("$avg", "$skills.years") }
            })
            .Sort(new BsonDocument { { "candidates", -1 }, { "_id", 1 } })
            .Limit(limit)
            .ToListAsync(ct);

        return rows.Select(r => new SkillStatDto(
                r["_id"].AsString,
                r["candidates"].ToInt32(),
                r["averageYears"].IsBsonNull ? null : Math.Round(r["averageYears"].ToDouble(), 1)))
            .ToList();
    }

    private static FilterDefinition<BsonDocument> BuildFilter(ResumeListFilter filter)
    {
        var match = Filter.Empty;

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            match &= Filter.Text(filter.Search); // text-індекс tx_resumes_fulltext (headline ×5, summary ×1)
        }

        if (!string.IsNullOrWhiteSpace(filter.Skill))
        {
            // $elemMatch: ОБИДВІ умови мають виконуватись для ОДНОГО елемента масиву skills
            // (multikey-індекс ix_resumes_skill_years { skills.name: 1, skills.years: -1 }).
            var skill = Filter.Eq("name", filter.Skill);
            if (filter.MinYears is not null)
            {
                skill &= Filter.Gte("years", filter.MinYears.Value);
            }

            match &= Filter.ElemMatch("skills", skill);
        }

        if (filter.Source is not null)
        {
            match &= Filter.Eq("source", filter.Source.Value.ToString());
        }

        if (!string.IsNullOrWhiteSpace(filter.Tag))
        {
            match &= Filter.Eq("tags", filter.Tag); // рівність з елементом масиву
        }

        return match;
    }
}
