namespace TalentProfiles.Application.Resumes;

/// <summary>Правила для навички в командах (дублюють інваріанти Skill, щоб відповісти 400 по полях ще до обробника).</summary>
public sealed class SkillInputValidator : AbstractValidator<SkillInput>
{
    public SkillInputValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Skill.MaxNameLength);
        RuleFor(x => x.Years).InclusiveBetween(0, Skill.MaxYears);
        RuleFor(x => x.Level).IsInEnum();
    }
}

public sealed class ContactInputValidator : AbstractValidator<ContactInput>
{
    public ContactInputValidator()
    {
        RuleFor(x => x.Phone).Matches(@"^\+?[0-9]{7,15}$")
            .WithMessage("'{PropertyName}' must contain 7-15 digits and may start with '+'.");
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.Links).Must(l => l is null || l.Count <= ContactInfo.MaxLinks)
            .WithMessage($"At most {ContactInfo.MaxLinks} links are allowed.");
        RuleForEach(x => x.Links)
            .OverrideIndexer((_, _, link, _) => "." + link.Key)
            .Must(l => Uri.TryCreate(l.Value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            .WithMessage((_, link) => $"Link '{link.Key}' must be an absolute http(s) URL.");
        RuleFor(x => x)
            .Must(c => !string.IsNullOrWhiteSpace(c.Phone) || !string.IsNullOrWhiteSpace(c.City) || c.Links is { Count: > 0 })
            .WithName("Contact")
            .WithMessage("Contact must have at least a phone, a city or a link.");
    }
}

/// <summary>Спільні правила «шапки» резюме для створення й оновлення.</summary>
internal static class ResumeProfileRules
{
    public static void Apply<T>(AbstractValidator<T> validator,
        Func<T, string> fullName, Func<T, string?> email, Func<T, string?> headline, Func<T, string?> summary,
        Func<T, ContactInput?> contact, Func<T, IReadOnlyList<string>?> tags)
    {
        validator.RuleFor(x => fullName(x)).NotEmpty().MaximumLength(Resume.MaxFullNameLength)
            .OverridePropertyName("CandidateFullName");
        validator.RuleFor(x => email(x)).EmailAddress().MaximumLength(Email.MaxLength)
            .When(x => !string.IsNullOrWhiteSpace(email(x)))
            .OverridePropertyName("CandidateEmail");
        validator.RuleFor(x => headline(x)).MaximumLength(Resume.MaxHeadlineLength).OverridePropertyName("Headline");
        validator.RuleFor(x => summary(x)).MaximumLength(Resume.MaxSummaryLength).OverridePropertyName("Summary");
        validator.RuleFor(x => contact(x)!).SetValidator(new ContactInputValidator())
            .When(x => contact(x) is not null)
            .OverridePropertyName("Contact");
        validator.RuleFor(x => tags(x)).Must(t => t is null || t.Count <= Resume.MaxTags)
            .WithMessage($"At most {Resume.MaxTags} tags are allowed.")
            .OverridePropertyName("Tags");
        validator.RuleForEach(x => tags(x)).NotEmpty().MaximumLength(Resume.MaxTagLength)
            .OverridePropertyName("Tags");
    }
}
