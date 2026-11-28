namespace TalentProfiles.Application.Resumes;

// ---------- Вхідні моделі команд (те, що надсилає клієнт) ----------

/// <summary>Навичка у команді. <c>years</c> і <c>level</c> необов'язкові.</summary>
public sealed record SkillInput(string Name, int? Years, SkillLevel? Level)
{
    public Skill ToValueObject() => new(Name, Years, Level);
}

/// <summary>Контакти у команді; <c>links</c> — довільні «назва → URL» (linkedin, github, behance …).</summary>
public sealed record ContactInput(string? Phone, string? City, IReadOnlyDictionary<string, string>? Links)
{
    public ContactInfo ToValueObject() => new(Phone, City, Links);
}

// ---------- DTO для відповідей API ----------

public sealed record SkillDto
{
    public string Name { get; init; } = "";
    public int? Years { get; init; }
    public SkillLevel? Level { get; init; }
}

public sealed record ContactDto
{
    public string? Phone { get; init; }
    public string? City { get; init; }
    public IReadOnlyDictionary<string, string> Links { get; init; } = new Dictionary<string, string>();
}

/// <summary>Повне резюме. <see cref="AdditionalSections"/> — секції документа поза моделлю (гнучка схема).</summary>
public sealed record ResumeDto
{
    public string Id { get; init; } = "";
    public long CandidateId { get; init; }
    public string CandidateFullName { get; init; } = "";
    public string? CandidateEmail { get; init; }
    public CandidateSource Source { get; init; }
    public string? Headline { get; init; }
    public string? Summary { get; init; }
    public ContactDto? Contact { get; init; }
    public IReadOnlyList<SkillDto> Skills { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Наприклад, experience, education, portfolio, preferences — у кожного резюме свій набір.</summary>
    public IReadOnlyDictionary<string, object?> AdditionalSections { get; init; } = new Dictionary<string, object?>();

    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }

    /// <summary>Версія документа; та сама, що в заголовку ETag.</summary>
    public int Version { get; init; }
}

/// <summary>Рядок списку резюме: з MongoDB вибираються лише ці поля (проєкція).</summary>
public sealed record ResumeSummaryDto
{
    public string Id { get; init; } = "";
    public long CandidateId { get; init; }
    public string CandidateFullName { get; init; } = "";
    public CandidateSource Source { get; init; }
    public string? Headline { get; init; }
    public IReadOnlyList<SkillDto> Skills { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
    public DateTime? UpdatedAt { get; init; }
    public int Version { get; init; }
}

/// <summary>Рядок статистики «топ навичок» (aggregation pipeline: $unwind → $group → $sort).</summary>
public sealed record SkillStatDto(string Skill, int Candidates, double? AverageYears);

/// <summary>Фільтр списку резюме — усі умови виконуються в MongoDB ($match), не в пам'яті.</summary>
public sealed record ResumeListFilter(
    string? Skill, int? MinYears, string? Search, CandidateSource? Source, string? Tag);
