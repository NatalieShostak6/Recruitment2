using System.Text.RegularExpressions;
using TalentProfiles.Domain.Common;
using TalentProfiles.Domain.Exceptions;

namespace TalentProfiles.Domain.ValueObjects;

/// <summary>
/// Оцінки співбесіди — вкладений документ <c>scores: { technical: 9, communication: 8, ..., total: 8.7 }</c>.
/// Набір критеріїв відкритий (у Лаб. 01 у різних раундів різні критерії), кожна оцінка — від 0 до 10.
/// <see cref="Total"/> не вводиться ззовні, а обчислюється: середнє, округлене до 0.1 (так пораховані
/// всі total у seed-даних Лаб. 01). Тому total завжди узгоджений з критеріями.
/// </summary>
public sealed partial class InterviewScores : ValueObject
{
    public const double MinScore = 0;
    public const double MaxScore = 10;
    public const int MaxCriteria = 10;
    public const string TotalField = "total";

    private readonly SortedDictionary<string, double> _criteria;

    public IReadOnlyDictionary<string, double> Criteria => _criteria;
    public double Total { get; }

    public InterviewScores(IReadOnlyDictionary<string, double> criteria)
    {
        if (criteria is null || criteria.Count == 0)
        {
            throw new DomainException("At least one score criterion is required.");
        }

        if (criteria.Count > MaxCriteria)
        {
            throw new DomainException($"At most {MaxCriteria} score criteria are allowed.");
        }

        _criteria = new SortedDictionary<string, double>(StringComparer.Ordinal);
        foreach (var (name, score) in criteria)
        {
            if (!IsValidCriterionName(name))
            {
                throw new DomainException(
                    $"Score criterion '{name}' must be a camelCase word (2-30 letters) and not '{TotalField}'.");
            }

            _criteria[name] = Guard.InRange(score, MinScore, MaxScore, $"Score '{name}'");
        }

        Total = Math.Round(_criteria.Values.Average(), 1, MidpointRounding.AwayFromZero);
    }

    public static bool IsValidCriterionName(string? name) =>
        name is not null && name != TotalField && CriterionPattern().IsMatch(name);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        foreach (var (name, score) in _criteria)
        {
            yield return name;
            yield return score;
        }
    }

    [GeneratedRegex("^[a-z][a-zA-Z]{1,29}$")]
    private static partial Regex CriterionPattern();
}
