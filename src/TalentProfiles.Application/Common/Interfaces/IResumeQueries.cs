using TalentProfiles.Application.Common.Models;
using TalentProfiles.Application.Resumes;

namespace TalentProfiles.Application.Common.Interfaces;

/// <summary>
/// Сторона ЧИТАННЯ (CQRS) для резюме. Обробники запитів звертаються сюди, а не до IMongoCollection:
/// Application не залежить від Infrastructure. Реалізація (Infrastructure) повертає одразу DTO —
/// через проєкції й aggregation pipeline, вибираючи з БД лише потрібні поля. Так само в eShop влаштовано IOrderQueries.
/// </summary>
public interface IResumeQueries
{
    Task<ResumeDto?> GetByIdAsync(ObjectId id, CancellationToken ct);

    /// <summary>Курсорна пагінація: документи з <c>_id &lt; after</c>, від нових до старих.</summary>
    Task<CursorPage<ResumeSummaryDto>> GetListAsync(ResumeListFilter filter, ObjectId? after, int limit,
        CancellationToken ct);

    Task<IReadOnlyList<SkillStatDto>> GetTopSkillsAsync(int limit, CancellationToken ct);
}
