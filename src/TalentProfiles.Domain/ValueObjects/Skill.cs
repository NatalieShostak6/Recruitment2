using TalentProfiles.Domain.Common;
using TalentProfiles.Domain.Enums;

namespace TalentProfiles.Domain.ValueObjects;

/// <summary>
/// Навичка резюме — елемент масиву <c>skills: [{ name, years?, level? }]</c>.
/// <c>years</c> і <c>level</c> необов'язкові: у Лаб. 01 є навички лише з назвою (гнучка схема).
/// </summary>
public sealed class Skill : ValueObject
{
    public const int MaxNameLength = 60;
    public const int MaxYears = 60;

    public string Name { get; }
    public int? Years { get; }
    public SkillLevel? Level { get; }

    public Skill(string name, int? years = null, SkillLevel? level = null)
    {
        Name = Guard.Required(name, "Skill name", MaxNameLength);
        Years = years is null ? null : Guard.InRange(years.Value, 0, MaxYears, "Skill years");
        Level = level is null ? null : Guard.Defined(level.Value, "Skill level");
    }

    /// <summary>Навички порівнюються за назвою без урахування регістру: "C#" і "c#" — одна навичка.</summary>
    public bool HasSameName(string name) => string.Equals(Name, name?.Trim(), StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name.ToLowerInvariant();
        yield return Years;
        yield return Level;
    }
}
