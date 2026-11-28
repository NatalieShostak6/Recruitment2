using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Application.Common.Models;
using TalentProfiles.Application.Common.Validation;

namespace TalentProfiles.Application.Resumes.Queries.GetResumesList;

/// <summary>
/// Список резюме з фільтрами й КУРСОРНОЮ пагінацією: <paramref name="After"/> — Id останнього резюме попередньої
/// сторінки (значення <c>nextCursor</c> з попередньої відповіді).
/// </summary>
/// <param name="Skill">Навичка (точна назва, наприклад "C#") — пошук по вкладеному масиву skills.</param>
/// <param name="MinYears">Мінімальний досвід у навичці <paramref name="Skill"/> (років).</param>
/// <param name="Search">Повнотекстовий пошук по headline і summary (text-індекс).</param>
/// <param name="Source">Джерело кандидата.</param>
/// <param name="Tag">Тег.</param>
/// <param name="After">Курсор: Id, після якого починається сторінка.</param>
/// <param name="Limit">Розмір сторінки, 1–100.</param>
public sealed record GetResumesListQuery(
    string? Skill = null,
    int? MinYears = null,
    string? Search = null,
    CandidateSource? Source = null,
    string? Tag = null,
    string? After = null,
    int Limit = 20) : IQuery<CursorPage<ResumeSummaryDto>>;

public sealed class GetResumesListQueryHandler(IResumeQueries queries)
    : IRequestHandler<GetResumesListQuery, CursorPage<ResumeSummaryDto>>
{
    public Task<CursorPage<ResumeSummaryDto>> Handle(GetResumesListQuery query, CancellationToken cancellationToken)
    {
        var filter = new ResumeListFilter(query.Skill?.Trim(), query.MinYears, query.Search?.Trim(), query.Source,
            query.Tag?.Trim().ToLowerInvariant());
        var after = query.After is null ? (ObjectId?)null : ObjectId.Parse(query.After);

        return queries.GetListAsync(filter, after, Math.Clamp(query.Limit, 1, ValidationRules.MaxPageSize),
            cancellationToken);
    }
}

public sealed class GetResumesListQueryValidator : AbstractValidator<GetResumesListQuery>
{
    public GetResumesListQueryValidator()
    {
        RuleFor(x => x.After!).MustBeObjectId().When(x => x.After is not null);
        RuleFor(x => x.Limit).InclusiveBetween(1, ValidationRules.MaxPageSize);
        RuleFor(x => x.Skill).MaximumLength(Skill.MaxNameLength);
        RuleFor(x => x.MinYears).InclusiveBetween(0, Skill.MaxYears);
        RuleFor(x => x.MinYears).Null().When(x => string.IsNullOrWhiteSpace(x.Skill))
            .WithMessage("'MinYears' can only be used together with 'Skill'.");
        RuleFor(x => x.Search).MaximumLength(100);
        RuleFor(x => x.Tag).MaximumLength(Resume.MaxTagLength);
        RuleFor(x => x.Source).IsInEnum();
    }
}
