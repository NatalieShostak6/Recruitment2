using TalentProfiles.Application.Common.Validation;

namespace TalentProfiles.Application.Resumes.Commands.UpdateResume;

public sealed class UpdateResumeCommandValidator : AbstractValidator<UpdateResumeCommand>
{
    public UpdateResumeCommandValidator()
    {
        RuleFor(x => x.Id).MustBeObjectId();
        RuleFor(x => x.ExpectedVersion).MustBeValidVersion();
        ResumeProfileRules.Apply(this, x => x.CandidateFullName, x => x.CandidateEmail, x => x.Headline,
            x => x.Summary, x => x.Contact, x => x.Tags);
    }
}
