using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Application.Common.Validation;

namespace TalentProfiles.Application.Resumes.Queries.GetResumeById;

/// <summary>Повне резюме разом із секціями поза моделлю (гнучка схема).</summary>
public sealed record GetResumeByIdQuery(string Id) : IQuery<ResumeDto>;

public sealed class GetResumeByIdQueryHandler(IResumeQueries queries) : IRequestHandler<GetResumeByIdQuery, ResumeDto>
{
    public async Task<ResumeDto> Handle(GetResumeByIdQuery query, CancellationToken cancellationToken) =>
        await queries.GetByIdAsync(ObjectId.Parse(query.Id), cancellationToken)
        ?? throw new NotFoundException(nameof(Resume), query.Id);
}

public sealed class GetResumeByIdQueryValidator : AbstractValidator<GetResumeByIdQuery>
{
    public GetResumeByIdQueryValidator() => RuleFor(x => x.Id).MustBeObjectId();
}
