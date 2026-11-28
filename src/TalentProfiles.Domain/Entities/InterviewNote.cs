using MongoDB.Bson;
using TalentProfiles.Domain.Common;
using TalentProfiles.Domain.Enums;
using TalentProfiles.Domain.Exceptions;
using TalentProfiles.Domain.ValueObjects;

namespace TalentProfiles.Domain.Entities;

/// <summary>
/// Нотатка інтерв'юера за раунд співбесіди — агрегат колекції <c>interviewNotes</c> (Лаб. 01).
/// <list type="bullet">
/// <item>Посилання: <c>applicationId</c>/<c>vacancyId</c> — на інші бази (HiringDb, VacancyCatalogDb), без FK;
/// <c>resumeId</c> — на резюме в цій самій базі.</item>
/// <item>Денормалізація: <c>vacancyTitle</c> — копія назви вакансії, щоб читати нотатки без звернення до Каталогу.</item>
/// <item>Вкладені документи: <c>interviewer</c> (Value Object), <c>scores</c> (Value Object), масив <c>comments</c>.</item>
/// </list>
/// Інваріанти: раунд 1–10; рекомендація StrongHire можлива лише з підсумковою оцінкою не нижче 8.
/// </summary>
public sealed class InterviewNote : BaseEntity
{
    public const int MinRound = 1;
    public const int MaxRound = 10;
    public const int MaxComments = 100;
    public const int MaxVacancyTitleLength = 200;
    public const double StrongHireMinTotal = 8.0;

    private List<Comment> _comments = []; // вкладений масив; не readonly — заповнює десеріалізатор

    public long ApplicationId { get; private set; }
    public ObjectId ResumeId { get; private set; }
    public long VacancyId { get; private set; }
    public string VacancyTitle { get; private set; } = "";
    public int Round { get; private set; }
    public InterviewStage Stage { get; private set; }
    public Interviewer Interviewer { get; private set; } = null!;
    public InterviewScores Scores { get; private set; } = null!;
    public Recommendation Recommendation { get; private set; }
    public IReadOnlyList<Comment> Comments => _comments.AsReadOnly();

    private InterviewNote() { } // для десеріалізації

    public InterviewNote(long applicationId, ObjectId resumeId, long vacancyId, string vacancyTitle, int round,
        InterviewStage stage, Interviewer interviewer, InterviewScores scores, Recommendation recommendation)
    {
        ApplicationId = Guard.Positive(applicationId, "ApplicationId");
        ResumeId = resumeId != ObjectId.Empty ? resumeId : throw new DomainException("ResumeId is required.");
        VacancyId = Guard.Positive(vacancyId, "VacancyId");
        VacancyTitle = Guard.Required(vacancyTitle, "Vacancy title", MaxVacancyTitleLength);
        Interviewer = interviewer ?? throw new DomainException("Interviewer is required.");
        SetAssessment(round, stage, scores, recommendation);
    }

    /// <summary>Переоцінка раунду: етап, номер раунду, оцінки й рекомендація змінюються разом.</summary>
    public void Reassess(int round, InterviewStage stage, InterviewScores scores, Recommendation recommendation)
    {
        SetAssessment(round, stage, scores, recommendation);
        Touch();
    }

    public void AddComment(string author, string text)
    {
        if (_comments.Count >= MaxComments)
        {
            throw new DomainException($"A note can have at most {MaxComments} comments.");
        }

        _comments.Add(new Comment(author, text, DateTime.UtcNow)); // вкладений документ
        Touch();
    }

    /// <summary>Спершу перевіряються ВСІ правила, потім змінюється стан: відхилена переоцінка не лишає нотатку напівзміненою.</summary>
    private void SetAssessment(int round, InterviewStage stage, InterviewScores scores, Recommendation recommendation)
    {
        Guard.InRange(round, MinRound, MaxRound, "Round");
        Guard.Defined(stage, "Stage");
        if (scores is null)
        {
            throw new DomainException("Scores are required.");
        }

        Guard.Defined(recommendation, "Recommendation");

        if (recommendation == Recommendation.StrongHire && scores.Total < StrongHireMinTotal)
        {
            throw new DomainException(
                $"StrongHire requires a total score of at least {StrongHireMinTotal} (actual: {scores.Total}).");
        }

        Round = round;
        Stage = stage;
        Scores = scores;
        Recommendation = recommendation;
    }
}
