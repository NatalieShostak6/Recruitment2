namespace TalentProfiles.Application.Common.Validation;

/// <summary>Спільні правила валідації, зокрема MongoDB-специфічні.</summary>
public static class ValidationRules
{
    public const int MaxPageSize = 100;

    /// <summary>Рядок — коректний ObjectId (24 hex-символи). Інакше запит не дійде до MongoDB.</summary>
    public static IRuleBuilderOptions<T, string> MustBeObjectId<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(id => ObjectId.TryParse(id, out _))
            .WithMessage("'{PropertyName}' must be a valid ObjectId (24 hex characters).");

    /// <summary>Версія з If-Match (або тіла) — невід'ємне число.</summary>
    public static IRuleBuilderOptions<T, int?> MustBeValidVersion<T>(this IRuleBuilder<T, int?> rule) =>
        rule.GreaterThanOrEqualTo(0).WithMessage("'{PropertyName}' must be a non-negative document version.");
}
