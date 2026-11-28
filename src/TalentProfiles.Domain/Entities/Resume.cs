using TalentProfiles.Domain.Common;
using TalentProfiles.Domain.Enums;
using TalentProfiles.Domain.Exceptions;
using TalentProfiles.Domain.ValueObjects;

namespace TalentProfiles.Domain.Entities;

/// <summary>
/// Резюме кандидата — агрегат колекції <c>resumes</c> (Лаб. 01).
/// <para>Модель описує ключові поля; решта секцій документа (experience, education, portfolio, preferences …)
/// різна в різних резюме і живе в <see cref="BaseEntity.AdditionalData"/> — так гнучка схема MongoDB
/// поєднується з інкапсуляцією.</para>
/// <para>Інваріанти: кандидат задано (<c>candidateId</c> з HiringDb), є ім'я, щонайменше одна навичка,
/// назви навичок унікальні без урахування регістру, теги — у нижньому регістрі без повторів.</para>
/// </summary>
public sealed class Resume : BaseEntity
{
    public const int MaxFullNameLength = 150;
    public const int MaxHeadlineLength = 200;
    public const int MaxSummaryLength = 2000;
    public const int MaxSkills = 50;
    public const int MaxTags = 20;
    public const int MaxTagLength = 30;

    // Вкладені масиви документа. Не readonly: їх заповнює десеріалізатор MongoDB.
    private List<Skill> _skills = [];
    private List<string> _tags = [];

    public long CandidateId { get; private set; }
    public string CandidateFullName { get; private set; } = "";
    public Email? CandidateEmail { get; private set; }
    public CandidateSource Source { get; private set; }
    public string? Headline { get; private set; }
    public string? Summary { get; private set; }
    public ContactInfo? Contact { get; private set; }
    public IReadOnlyList<Skill> Skills => _skills.AsReadOnly();
    public IReadOnlyList<string> Tags => _tags.AsReadOnly();

    private Resume() { } // для десеріалізації

    public Resume(long candidateId, string candidateFullName, CandidateSource source, IEnumerable<Skill> skills,
        Email? candidateEmail = null, string? headline = null, string? summary = null,
        ContactInfo? contact = null, IEnumerable<string>? tags = null)
    {
        CandidateId = Guard.Positive(candidateId, "CandidateId");
        Source = Guard.Defined(source, "Source");
        SetProfile(candidateFullName, candidateEmail, headline, summary, contact, tags);

        foreach (var skill in skills ?? throw new DomainException("Skills are required."))
        {
            AppendSkill(skill);
        }

        EnsureHasSkills();
    }

    /// <summary>Оновлює «шапку» резюме. Навички змінюються окремими методами, бо мають власні правила.</summary>
    public void UpdateProfile(string candidateFullName, Email? candidateEmail, string? headline, string? summary,
        ContactInfo? contact, IEnumerable<string>? tags)
    {
        SetProfile(candidateFullName, candidateEmail, headline, summary, contact, tags);
        Touch();
    }

    public void AddSkill(Skill skill)
    {
        AppendSkill(skill);
        Touch();
    }

    public void RemoveSkill(string name)
    {
        var skill = _skills.FirstOrDefault(s => s.HasSameName(name))
            ?? throw new DomainException($"Resume has no skill '{name}'.");

        if (_skills.Count == 1)
        {
            throw new DomainException("A resume must list at least one skill."); // перевірка ДО зміни стану
        }

        _skills.Remove(skill);
        Touch();
    }

    /// <summary>Спершу валідуються всі значення, потім вони присвоюються: помилка не лишає резюме напівзміненим.</summary>
    private void SetProfile(string candidateFullName, Email? candidateEmail, string? headline, string? summary,
        ContactInfo? contact, IEnumerable<string>? tags)
    {
        var fullName = Guard.Required(candidateFullName, "Candidate full name", MaxFullNameLength);
        var validHeadline = Guard.Optional(headline, "Headline", MaxHeadlineLength);
        var validSummary = Guard.Optional(summary, "Summary", MaxSummaryLength);
        var normalizedTags = NormalizeTags(tags);

        CandidateFullName = fullName;
        CandidateEmail = candidateEmail;
        Headline = validHeadline;
        Summary = validSummary;
        Contact = contact;
        _tags = normalizedTags;
    }

    private void AppendSkill(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        if (_skills.Any(s => s.HasSameName(skill.Name)))
        {
            throw new DomainException($"Skill '{skill.Name}' is already listed in the resume.");
        }

        if (_skills.Count >= MaxSkills)
        {
            throw new DomainException($"A resume can list at most {MaxSkills} skills.");
        }

        _skills.Add(skill);
    }

    private void EnsureHasSkills()
    {
        if (_skills.Count == 0)
        {
            throw new DomainException("A resume must list at least one skill.");
        }
    }

    private static List<string> NormalizeTags(IEnumerable<string>? tags)
    {
        var result = (tags ?? [])
            .Select(t => Guard.Required(t, "Tag", MaxTagLength).ToLowerInvariant())
            .Distinct()
            .ToList();

        return result.Count <= MaxTags
            ? result
            : throw new DomainException($"A resume can have at most {MaxTags} tags.");
    }
}
