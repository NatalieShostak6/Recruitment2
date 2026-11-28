using TalentProfiles.Application.Common.Interfaces;

namespace TalentProfiles.Application.Resumes.Queries.GetTopSkills;

/// <summary>Топ навичок серед усіх резюме: скільки кандидатів і середній досвід (aggregation pipeline).</summary>
public sealed record GetTopSkillsQuery(int Limit = 10) : IQuery<IReadOnlyList<SkillStatDto>>;

public sealed class GetTopSkillsQueryHandler(IResumeQueries queries)
    : IRequestHandler<GetTopSkillsQuery, IReadOnlyList<SkillStatDto>>
{
    public Task<IReadOnlyList<SkillStatDto>> Handle(GetTopSkillsQuery query, CancellationToken cancellationToken) =>
        queries.GetTopSkillsAsync(query.Limit, cancellationToken);
}

public sealed class GetTopSkillsQueryValidator : AbstractValidator<GetTopSkillsQuery>
{
    public GetTopSkillsQueryValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, 50);
}
