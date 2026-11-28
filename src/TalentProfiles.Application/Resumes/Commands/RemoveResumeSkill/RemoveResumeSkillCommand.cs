using TalentProfiles.Application.Common;
using TalentProfiles.Application.Common.Validation;
using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.Resumes.Commands.RemoveResumeSkill;

/// <summary>Прибрати навичку. Останню навичку прибрати не можна (резюме без навичок — порушення інваріанта).</summary>
public sealed record RemoveResumeSkillCommand(string ResumeId, string SkillName, int? ExpectedVersion)
    : ICommand<ResumeDto>;

public sealed class RemoveResumeSkillCommandHandler(IResumeRepository resumes, IMapper mapper)
    : IRequestHandler<RemoveResumeSkillCommand, ResumeDto>
{
    public async Task<ResumeDto> Handle(RemoveResumeSkillCommand command, CancellationToken cancellationToken)
    {
        var resume = await resumes.GetByIdAsync(ObjectId.Parse(command.ResumeId), cancellationToken)
                     ?? throw new NotFoundException(nameof(Resume), command.ResumeId);
        Concurrency.EnsureVersion(resume, command.ExpectedVersion, nameof(Resume));

        resume.RemoveSkill(command.SkillName);

        await resumes.UpdateAsync(resume, cancellationToken);
        return mapper.Map<ResumeDto>(resume);
    }
}

public sealed class RemoveResumeSkillCommandValidator : AbstractValidator<RemoveResumeSkillCommand>
{
    public RemoveResumeSkillCommandValidator()
    {
        RuleFor(x => x.ResumeId).MustBeObjectId();
        RuleFor(x => x.SkillName).NotEmpty().MaximumLength(Skill.MaxNameLength);
        RuleFor(x => x.ExpectedVersion).MustBeValidVersion();
    }
}
