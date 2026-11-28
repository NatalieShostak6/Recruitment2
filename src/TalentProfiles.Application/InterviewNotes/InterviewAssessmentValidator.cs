namespace TalentProfiles.Application.InterviewNotes;

/// <summary>Спільні поля оцінки раунду в командах створення й оновлення нотатки.</summary>
public interface IInterviewAssessment
{
    int Round { get; }
    InterviewStage Stage { get; }
    IReadOnlyDictionary<string, double> Scores { get; }
    Recommendation Recommendation { get; }
}

/// <summary>
/// Правила оцінки раунду (включаються в обидва валідатори через <c>Include</c>). Помилки по окремих
/// оцінках мають ключі на зразок <c>Scores.technical</c>.
/// Правило «StrongHire лише з total ≥ 8» навмисно лишено домену: воно залежить від обчисленого total,
/// а DomainException теж повертається як 400.
/// </summary>
public sealed class InterviewAssessmentValidator<T> : AbstractValidator<T> where T : IInterviewAssessment
{
    public InterviewAssessmentValidator()
    {
        RuleFor(x => x.Round).InclusiveBetween(InterviewNote.MinRound, InterviewNote.MaxRound);
        RuleFor(x => x.Stage).IsInEnum();
        RuleFor(x => x.Recommendation).IsInEnum();

        RuleFor(x => x.Scores)
            .Cascade(CascadeMode.Stop) // без scores перевірка кількості не виконується
            .NotEmpty().WithMessage("At least one score criterion is required.")
            .Must(s => s.Count <= InterviewScores.MaxCriteria)
            .WithMessage($"At most {InterviewScores.MaxCriteria} score criteria are allowed.");

        RuleForEach(x => x.Scores)
            .OverrideIndexer((_, _, s, _) => "." + s.Key)
            .Must(s => InterviewScores.IsValidCriterionName(s.Key))
            .WithMessage((_, s) => $"Criterion '{s.Key}' must be a camelCase word (2-30 letters) and not 'total'.")
            .Must(s => s.Value is >= InterviewScores.MinScore and <= InterviewScores.MaxScore)
            .WithMessage((_, s) =>
                $"Score '{s.Key}' must be between {InterviewScores.MinScore} and {InterviewScores.MaxScore} (actual: {s.Value}).");
    }
}

public sealed class InterviewerInputValidator : AbstractValidator<InterviewerInput>
{
    public InterviewerInputValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().MaximumLength(50);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Role).MaximumLength(100);
    }
}
