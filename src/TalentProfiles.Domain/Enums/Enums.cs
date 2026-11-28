namespace TalentProfiles.Domain.Enums;

// Значення збігаються з enum-ами JSON Schema колекцій Лаб. 01; у документі зберігаються рядками.

/// <summary>Звідки прийшов кандидат (<c>resumes.source</c>).</summary>
public enum CandidateSource
{
    Website,
    Referral,
    LinkedIn,
    JobBoard,
    Event
}

/// <summary>Рівень володіння навичкою (<c>resumes.skills[].level</c>).</summary>
public enum SkillLevel
{
    Basic,
    Intermediate,
    Advanced,
    Expert
}

/// <summary>Етап співбесіди (<c>interviewNotes.stage</c>).</summary>
public enum InterviewStage
{
    Screening,
    Technical,
    Final
}

/// <summary>Рекомендація інтерв'юера (<c>interviewNotes.recommendation</c>).</summary>
public enum Recommendation
{
    StrongHire,
    Hire,
    Hold,
    NoHire
}
