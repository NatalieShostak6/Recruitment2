using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.Resumes.Commands.CreateResume;

public sealed class CreateResumeCommandValidator : AbstractValidator<CreateResumeCommand>
{
    public CreateResumeCommandValidator(IResumeRepository resumes)
    {
        RuleFor(x => x.CandidateId).GreaterThan(0);
        RuleFor(x => x.Source).IsInEnum();
        ResumeProfileRules.Apply(this, x => x.CandidateFullName, x => x.CandidateEmail, x => x.Headline,
            x => x.Summary, x => x.Contact, x => x.Tags);

        RuleFor(x => x.Skills)
            .Cascade(CascadeMode.Stop) // без skills наступні Must не виконуються (інакше NullReferenceException → 500)
            .NotEmpty().WithMessage("At least one skill is required.")
            .Must(s => s.Count <= Resume.MaxSkills).WithMessage($"At most {Resume.MaxSkills} skills are allowed.")
            .Must(s => s.Where(i => i?.Name is not null)
                        .GroupBy(i => i.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                        .All(g => g.Count() == 1))
            .WithMessage("Skill names must be unique.");
        RuleForEach(x => x.Skills).NotNull().SetValidator(new SkillInputValidator());

        // Асинхронна валідація із запитом до MongoDB: одне резюме на кандидата.
        // Якщо два запити пройдуть перевірку одночасно, другий зупинить unique-індекс ux_resumes_candidateId (409).
        RuleFor(x => x.CandidateId)
            .MustAsync(async (candidateId, ct) => !await resumes.ExistsForCandidateAsync(candidateId, ct))
            .WithMessage("Candidate {PropertyValue} already has a resume.")
            .When(x => x.CandidateId > 0);
    }
}
