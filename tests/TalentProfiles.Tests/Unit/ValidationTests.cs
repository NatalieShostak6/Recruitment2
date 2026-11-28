using FluentValidation;
using Moq;
using MongoDB.Bson;
using TalentProfiles.Application.InterviewNotes.Commands.CreateInterviewNote;
using TalentProfiles.Application.InterviewNotes.Commands.UpdateInterviewNote;
using TalentProfiles.Application.InterviewNotes.Queries.GetInterviewNoteById;
using TalentProfiles.Application.Resumes;
using TalentProfiles.Application.Resumes.Commands.CreateResume;
using TalentProfiles.Application.Resumes.Queries.GetResumesList;
using TalentProfiles.Domain.Enums;
using TalentProfiles.Domain.Interfaces;
using TalentProfiles.Tests.Support;

namespace TalentProfiles.Tests.Unit;

/// <summary>Валідатори FluentValidation: синхронні правила, MongoDB-специфічні (ObjectId) й асинхронні з запитом до БД.</summary>
public class ValidationTests
{
    static ValidationTests() => ValidatorOptions.Global.LanguageManager.Culture = new System.Globalization.CultureInfo("en");

    private readonly Mock<IResumeRepository> _resumes = new();
    private readonly Mock<IInterviewNoteRepository> _notes = new();

    public ValidationTests()
    {
        _resumes.Setup(r => r.ExistsAsync(It.IsAny<ObjectId>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _notes.Setup(n => n.ExistsAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
    }

    private CreateInterviewNoteCommandValidator NoteValidator => new(_resumes.Object, _notes.Object);

    [Fact]
    public async Task Valid_note_passes()
    {
        var result = await NoteValidator.ValidateAsync(TestData.CreateNote());
        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public async Task Score_out_of_range_is_reported_per_criterion()
    {
        var result = await NoteValidator.ValidateAsync(TestData.CreateNote(technical: 15));

        var error = Assert.Single(result.Errors);
        Assert.Equal("Scores.technical", error.PropertyName);
        Assert.Contains("between 0 and 10", error.ErrorMessage);
    }

    [Fact]
    public async Task All_errors_are_collected_together()
    {
        var command = TestData.CreateNote(applicationId: 0, round: 11, resumeId: "nope", technical: -1) with
        {
            VacancyTitle = "",
            Interviewer = new("", "", null)
        };

        var result = await NoteValidator.ValidateAsync(command);

        Assert.Equal(
            ["ApplicationId", "Interviewer.DisplayName", "Interviewer.UserId", "ResumeId", "Round", "Scores.technical", "VacancyTitle"],
            result.Errors.Select(e => e.PropertyName).Distinct().Order());
        // Для явно некоректних полів асинхронні правила не ходять у БД.
        _resumes.Verify(r => r.ExistsAsync(It.IsAny<ObjectId>(), It.IsAny<CancellationToken>()), Times.Never);
        _notes.Verify(n => n.ExistsAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Unknown_resume_is_rejected_by_async_rule()
    {
        _resumes.Setup(r => r.ExistsAsync(It.IsAny<ObjectId>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await NoteValidator.ValidateAsync(TestData.CreateNote());

        Assert.Contains(result.Errors, e => e.PropertyName == "ResumeId" && e.ErrorMessage.Contains("does not exist"));
    }

    [Fact]
    public async Task Second_note_for_the_same_round_is_rejected_by_async_rule()
    {
        _notes.Setup(n => n.ExistsAsync(100, 1, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await NoteValidator.ValidateAsync(TestData.CreateNote(applicationId: 100, round: 1));

        var error = Assert.Single(result.Errors);
        Assert.Equal("Round 1 of application 100 already has an interview note.", error.ErrorMessage);
    }

    [Fact]
    public void Async_rules_cannot_be_run_synchronously_by_mistake() =>
        Assert.Throws<AsyncValidatorInvokedSynchronouslyException>(() => NoteValidator.Validate(TestData.CreateNote()));

    [Theory]
    [InlineData("not-an-object-id")]
    [InlineData("65000000000000000000100")]   // 23 символи
    [InlineData("zz0000000000000000001001")]  // не hex
    public void Invalid_ObjectId_is_rejected(string id)
    {
        var result = new GetInterviewNoteByIdQueryValidator().Validate(new GetInterviewNoteByIdQuery(id));
        Assert.Equal("Id must be a valid ObjectId", Assert.Single(result.Errors).ErrorMessage);
    }

    [Fact]
    public void Update_note_validates_scores_and_version()
    {
        var result = new UpdateInterviewNoteCommandValidator().Validate(new UpdateInterviewNoteCommand
        {
            Id = TestData.OlenaRound1NoteId.ToString(),
            ExpectedVersion = -1,
            Round = 1,
            Stage = InterviewStage.Final,
            Scores = new Dictionary<string, double> { ["total"] = 5 },
            Recommendation = (Recommendation)42
        });

        Assert.Equal(["ExpectedVersion", "Recommendation", "Scores.total"], result.Errors.Select(e => e.PropertyName).Order());
    }

    [Fact]
    public async Task Resume_for_a_candidate_who_already_has_one_is_rejected()
    {
        _resumes.Setup(r => r.ExistsForCandidateAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await new CreateResumeCommandValidator(_resumes.Object).ValidateAsync(TestData.CreateResume(candidateId: 1));

        Assert.Equal("Candidate 1 already has a resume.", Assert.Single(result.Errors).ErrorMessage);
    }

    [Fact]
    public async Task Resume_input_rules_cover_nested_documents()
    {
        var command = TestData.CreateResume() with
        {
            CandidateEmail = "bad",
            Contact = new ContactInput("12", null, new Dictionary<string, string> { ["github"] = "github.com/x" }),
            Skills = [new SkillInput("C#", 99, null), new SkillInput("c#", null, null)]
        };

        var result = await new CreateResumeCommandValidator(_resumes.Object).ValidateAsync(command);

        Assert.Equal(
            ["CandidateEmail", "Contact.Links.github", "Contact.Phone", "Skills", "Skills[0].Years"],
            result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    [Fact]
    public async Task Missing_collections_are_validation_errors_not_crashes()
    {
        var resume = await new CreateResumeCommandValidator(_resumes.Object)
            .ValidateAsync(TestData.CreateResume() with { Skills = null! });
        var note = await NoteValidator.ValidateAsync(TestData.CreateNote() with { Scores = null!, Interviewer = null! });

        Assert.Equal("At least one skill is required.", Assert.Single(resume.Errors).ErrorMessage);
        Assert.Equal(["Interviewer", "Scores"], note.Errors.Select(e => e.PropertyName).Order());
    }

    [Fact]
    public void List_query_rules()
    {
        var validator = new GetResumesListQueryValidator();

        Assert.True(validator.Validate(new GetResumesListQuery(Skill: "C#", MinYears: 5)).IsValid);
        Assert.Contains(validator.Validate(new GetResumesListQuery(MinYears: 5)).Errors,
            e => e.ErrorMessage.Contains("only be used together with 'Skill'"));
        Assert.Contains(validator.Validate(new GetResumesListQuery(After: "bad")).Errors, e => e.PropertyName == "After");
        Assert.Contains(validator.Validate(new GetResumesListQuery(Limit: 101)).Errors, e => e.PropertyName == "Limit");
    }
}
