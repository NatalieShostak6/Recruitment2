using TalentProfiles.Application.InterviewNotes;
using TalentProfiles.Application.InterviewNotes.Commands.CreateInterviewNote;
using TalentProfiles.Application.Resumes;
using TalentProfiles.Application.Resumes.Commands.CreateResume;
using TalentProfiles.Domain.Entities;
using TalentProfiles.Domain.Enums;
using TalentProfiles.Domain.ValueObjects;
using MongoDB.Bson;

namespace TalentProfiles.Tests.Support;

/// <summary>Ідентифікатори seed-даних Лаб. 01 і фабрики коректних об'єктів для тестів.</summary>
public static class TestData
{
    // Детерміновані ObjectId зі скрипта Лаб. 01: "65" + номер, доповнений нулями до 24 символів.
    public static readonly ObjectId OlenaResumeId = ObjectId.Parse("650000000000000000001001");
    public static readonly ObjectId AndriiResumeId = ObjectId.Parse("650000000000000000001002");
    public static readonly ObjectId PetroResumeId = ObjectId.Parse("650000000000000000001006");
    public static readonly ObjectId OlenaRound1NoteId = ObjectId.Parse("650000000000000000002001");
    public static readonly ObjectId OlenaRound2NoteId = ObjectId.Parse("650000000000000000002002");

    public const int SeedResumes = 6;
    public const int SeedNotes = 5;

    public static Resume Resume(long candidateId = 100, params string[] skills) =>
        new(candidateId, "Test Candidate", CandidateSource.Website,
            (skills.Length == 0 ? ["C#"] : skills).Select(s => new Skill(s, 3, SkillLevel.Advanced)),
            new Email("test.candidate@example.com"), "Developer", "Summary text",
            new ContactInfo("+380501234567", "Kyiv", new Dictionary<string, string> { ["github"] = "https://github.com/test" }),
            ["dotnet"]);

    public static InterviewNote Note(long applicationId = 100, int round = 1, ObjectId? resumeId = null) =>
        new(applicationId, resumeId ?? ObjectId.GenerateNewId(), 1, "Senior .NET Developer", round,
            InterviewStage.Technical, new Interviewer("u-101", "Тарас Гнатюк", "Tech Lead"),
            new InterviewScores(new Dictionary<string, double> { ["technical"] = 9, ["communication"] = 8 }),
            Recommendation.Hire);

    public static CreateInterviewNoteCommand CreateNote(long applicationId = 100, int round = 1, string? resumeId = null,
        double technical = 8, Recommendation recommendation = Recommendation.Hire) =>
        new(applicationId, resumeId ?? AndriiResumeId.ToString(), 1, "Senior .NET Developer", round,
            InterviewStage.Technical, new InterviewerInput("u-101", "Тарас Гнатюк", "Tech Lead"),
            new Dictionary<string, double> { ["technical"] = technical, ["communication"] = 8 },
            recommendation);

    public static CreateResumeCommand CreateResume(long candidateId = 500) =>
        new(candidateId, "Demo Candidate", "demo.candidate@example.com", CandidateSource.Referral,
            "Middle .NET Developer", "ASP.NET Core, MongoDB, CQRS.",
            new ContactInput(null, "Kyiv", new Dictionary<string, string> { ["github"] = "https://github.com/demo" }),
            [new SkillInput("C#", 4, SkillLevel.Advanced), new SkillInput("MongoDB", 2, null)],
            ["dotnet", "Demo"]);
}
