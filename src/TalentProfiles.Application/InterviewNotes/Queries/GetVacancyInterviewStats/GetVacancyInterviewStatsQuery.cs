using TalentProfiles.Application.Common.Interfaces;

namespace TalentProfiles.Application.InterviewNotes.Queries.GetVacancyInterviewStats;

/// <summary>
/// Середня оцінка співбесід і розподіл рекомендацій по вакансіях. vacancyTitle денормалізований у нотатках,
/// тому звертатися до бази Каталогу не потрібно.
/// </summary>
public sealed record GetVacancyInterviewStatsQuery : IQuery<IReadOnlyList<VacancyInterviewStatsDto>>;

public sealed class GetVacancyInterviewStatsQueryHandler(IInterviewNoteQueries queries)
    : IRequestHandler<GetVacancyInterviewStatsQuery, IReadOnlyList<VacancyInterviewStatsDto>>
{
    public Task<IReadOnlyList<VacancyInterviewStatsDto>> Handle(GetVacancyInterviewStatsQuery query,
        CancellationToken cancellationToken) =>
        queries.GetVacancyStatsAsync(cancellationToken);
}
