using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Application.Common.Models;
using TalentProfiles.Application.Common.Validation;

namespace TalentProfiles.Application.InterviewNotes.Queries.GetInterviewNotesList;

/// <summary>Список нотаток (від нових до старих) з фільтрами й пагінацією за номером сторінки.</summary>
public sealed record GetInterviewNotesListQuery(
    string? ResumeId = null,
    long? ApplicationId = null,
    long? VacancyId = null,
    string? InterviewerId = null,
    Recommendation? Recommendation = null,
    int Page = 1,
    int PageSize = 20) : IQuery<PagedResult<InterviewNoteSummaryDto>>;

public sealed class GetInterviewNotesListQueryHandler(IInterviewNoteQueries queries)
    : IRequestHandler<GetInterviewNotesListQuery, PagedResult<InterviewNoteSummaryDto>>
{
    public Task<PagedResult<InterviewNoteSummaryDto>> Handle(GetInterviewNotesListQuery query,
        CancellationToken cancellationToken)
    {
        var filter = new InterviewNoteListFilter(query.ResumeId, query.ApplicationId, query.VacancyId,
            query.InterviewerId?.Trim(), query.Recommendation);

        return queries.GetListAsync(filter, query.Page, Math.Clamp(query.PageSize, 1, ValidationRules.MaxPageSize),
            cancellationToken);
    }
}

public sealed class GetInterviewNotesListQueryValidator : AbstractValidator<GetInterviewNotesListQuery>
{
    public GetInterviewNotesListQueryValidator()
    {
        RuleFor(x => x.ResumeId!).MustBeObjectId().When(x => x.ResumeId is not null);
        RuleFor(x => x.ApplicationId).GreaterThan(0);
        RuleFor(x => x.VacancyId).GreaterThan(0);
        RuleFor(x => x.InterviewerId).MaximumLength(50);
        RuleFor(x => x.Recommendation).IsInEnum();
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, ValidationRules.MaxPageSize);
    }
}
