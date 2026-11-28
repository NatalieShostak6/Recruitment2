using TalentProfiles.Application.Common.Models;
using TalentProfiles.Application.InterviewNotes;

namespace TalentProfiles.Application.Common.Interfaces;

/// <summary>Сторона читання (CQRS) для нотаток співбесід; реалізація — в Infrastructure.</summary>
public interface IInterviewNoteQueries
{
    Task<InterviewNoteDto?> GetByIdAsync(ObjectId id, CancellationToken ct);

    /// <summary>Пагінація за номером сторінки (skip/limit) з totalCount — усе в одному aggregation pipeline.</summary>
    Task<PagedResult<InterviewNoteSummaryDto>> GetListAsync(InterviewNoteListFilter filter, int page, int pageSize,
        CancellationToken ct);

    Task<IReadOnlyList<VacancyInterviewStatsDto>> GetVacancyStatsAsync(CancellationToken ct);
}
