namespace TalentProfiles.Application.InterviewNotes;

// ---------- Вхідні моделі команд ----------

/// <summary>Хто проводив співбесіду: <c>userId</c> — ідентифікатор користувача, <c>role</c> необов'язкова.</summary>
public sealed record InterviewerInput(string UserId, string DisplayName, string? Role)
{
    public Interviewer ToValueObject() => new(UserId, DisplayName, Role);
}

// ---------- DTO для відповідей API ----------

public sealed record InterviewerDto
{
    public string UserId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string? Role { get; init; }
}

public sealed record CommentDto
{
    public string Author { get; init; } = "";
    public string Text { get; init; } = "";
    public DateTime CreatedAt { get; init; }
}

/// <summary>Повна нотатка з вкладеними interviewer, scores і comments.</summary>
public sealed record InterviewNoteDto
{
    public string Id { get; init; } = "";
    public long ApplicationId { get; init; }
    public string ResumeId { get; init; } = "";
    public long VacancyId { get; init; }
    public string VacancyTitle { get; init; } = "";
    public int Round { get; init; }
    public InterviewStage Stage { get; init; }
    public InterviewerDto Interviewer { get; init; } = new();

    /// <summary>Оцінки за критеріями (0–10).</summary>
    public IReadOnlyDictionary<string, double> Scores { get; init; } = new Dictionary<string, double>();

    /// <summary>Підсумок — середнє за критеріями, округлене до 0.1 (поле <c>scores.total</c> у документі).</summary>
    public double TotalScore { get; init; }

    public Recommendation Recommendation { get; init; }
    public IReadOnlyList<CommentDto> Comments { get; init; } = [];
    public IReadOnlyDictionary<string, object?> AdditionalSections { get; init; } = new Dictionary<string, object?>();
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
    public int Version { get; init; }
}

/// <summary>Рядок списку нотаток (проєкція в MongoDB: замість масиву коментарів — лише їх кількість).</summary>
public sealed record InterviewNoteSummaryDto
{
    public string Id { get; init; } = "";
    public long ApplicationId { get; init; }
    public string ResumeId { get; init; } = "";
    public string VacancyTitle { get; init; } = "";
    public int Round { get; init; }
    public InterviewStage Stage { get; init; }
    public string InterviewerName { get; init; } = "";
    public double TotalScore { get; init; }
    public Recommendation Recommendation { get; init; }
    public int CommentsCount { get; init; }
    public DateTime CreatedAt { get; init; }
    public int Version { get; init; }
}

/// <summary>Підсумки співбесід по вакансії (aggregation pipeline: $group за vacancyId).</summary>
public sealed record VacancyInterviewStatsDto(
    long VacancyId,
    string VacancyTitle,
    int Rounds,
    double AverageTotal,
    IReadOnlyDictionary<string, int> Recommendations);

/// <summary>Фільтр списку нотаток — виконується в MongoDB ($match).</summary>
public sealed record InterviewNoteListFilter(
    string? ResumeId, long? ApplicationId, long? VacancyId, string? InterviewerId, Recommendation? Recommendation);
