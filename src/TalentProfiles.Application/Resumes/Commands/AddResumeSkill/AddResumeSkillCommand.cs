using TalentProfiles.Application.Common;
using TalentProfiles.Application.Common.Validation;
using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.Resumes.Commands.AddResumeSkill;

/// <summary>Додати навичку до резюме. Дубль назви (без урахування регістру) — порушення правила домену, 400.</summary>
public sealed record AddResumeSkillCommand : ICommand<ResumeDto>
{
    public string ResumeId { get; init; } = "";
    public int? ExpectedVersion { get; init; }
    public string Name { get; init; } = "";
    public int? Years { get; init; }
    public SkillLevel? Level { get; init; }
}

public sealed class AddResumeSkillCommandHandler(IResumeRepository resumes, IMapper mapper)
    : IRequestHandler<AddResumeSkillCommand, ResumeDto>
{
    public async Task<ResumeDto> Handle(AddResumeSkillCommand command, CancellationToken cancellationToken)
    {
        var resume = await resumes.GetByIdAsync(ObjectId.Parse(command.ResumeId), cancellationToken)
                     ?? throw new NotFoundException(nameof(Resume), command.ResumeId);
        Concurrency.EnsureVersion(resume, command.ExpectedVersion, nameof(Resume));

        resume.AddSkill(new Skill(command.Name, command.Years, command.Level));

        await resumes.UpdateAsync(resume, cancellationToken);
        return mapper.Map<ResumeDto>(resume);
    }
}

public sealed class AddResumeSkillCommandValidator : AbstractValidator<AddResumeSkillCommand>
{
    public AddResumeSkillCommandValidator()
    {
        RuleFor(x => x.ResumeId).MustBeObjectId();
        RuleFor(x => x.ExpectedVersion).MustBeValidVersion();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Skill.MaxNameLength);
        RuleFor(x => x.Years).InclusiveBetween(0, Skill.MaxYears);
        RuleFor(x => x.Level).IsInEnum();
    }
}
