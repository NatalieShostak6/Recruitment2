using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Application.Common.Validation;

namespace TalentProfiles.Application.InterviewNotes.Queries.GetInterviewNoteById;

public sealed record GetInterviewNoteByIdQuery(string Id) : IQuery<InterviewNoteDto>;

public sealed class GetInterviewNoteByIdQueryHandler(IInterviewNoteQueries queries)
    : IRequestHandler<GetInterviewNoteByIdQuery, InterviewNoteDto>
{
    public async Task<InterviewNoteDto> Handle(GetInterviewNoteByIdQuery query, CancellationToken cancellationToken) =>
        await queries.GetByIdAsync(ObjectId.Parse(query.Id), cancellationToken)
        ?? throw new NotFoundException(nameof(InterviewNote), query.Id);
}

public sealed class GetInterviewNoteByIdQueryValidator : AbstractValidator<GetInterviewNoteByIdQuery>
{
    public GetInterviewNoteByIdQueryValidator() =>
        RuleFor(x => x.Id).MustBeObjectId().WithMessage("Id must be a valid ObjectId");
}
