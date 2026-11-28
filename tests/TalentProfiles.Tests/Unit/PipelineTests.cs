using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using MongoDB.Bson;
using TalentProfiles.Application.Common.Behaviors;
using TalentProfiles.Application.Common.Exceptions;
using TalentProfiles.Application.Common.Interfaces;
using TalentProfiles.Application.InterviewNotes.Commands.CreateInterviewNote;
using TalentProfiles.Application.InterviewNotes.Commands.UpdateInterviewNote;
using TalentProfiles.Application.Resumes.Commands.CreateResume;
using TalentProfiles.Application.Resumes.Commands.DeleteResume;
using TalentProfiles.Application.Resumes.Queries.GetResumeById;
using TalentProfiles.Domain.Entities;
using TalentProfiles.Domain.Enums;
using TalentProfiles.Domain.Exceptions;
using TalentProfiles.Domain.Interfaces;
using TalentProfiles.Tests.Support;
using ValidationException = FluentValidation.ValidationException;

namespace TalentProfiles.Tests.Unit;

/// <summary>
/// Pipeline MediatR зі справжньою реєстрацією AddApplication(): behaviors, валідатори, обробники.
/// Репозиторії й запити — моки, тож видно, чи дійшов запит до сховища.
/// </summary>
public class PipelineTests
{
    private readonly Mock<IResumeRepository> _resumes = new();
    private readonly Mock<IInterviewNoteRepository> _notes = new();
    private readonly Mock<IResumeQueries> _resumeQueries = new();
    private readonly LogCollector _logs = new();
    private readonly ServiceProvider _provider;

    public PipelineTests()
    {
        _resumes.Setup(r => r.ExistsAsync(It.IsAny<ObjectId>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _provider = TestServices.ApplicationOnly(services =>
        {
            services.AddSingleton(_resumes.Object);
            services.AddSingleton(_notes.Object);
            services.AddSingleton(_resumeQueries.Object);
            services.AddSingleton(Mock.Of<IInterviewNoteQueries>());
        }, _logs);
    }

    private Task<T> Send<T>(IRequest<T> request)
    {
        using var scope = _provider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }

    private Task Send(IRequest request)
    {
        using var scope = _provider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }

    private IEnumerable<string> PipelineLog => _logs.Messages("LoggingBehavior");

    // --- Контрольна точка Частини 4: «команда з Rating = 10 повертає помилку валідації,
    //     а в логах LoggingBehavior видно, що обробник не виконувався» ---
    [Fact]
    public async Task Invalid_command_is_rejected_before_the_handler_and_the_log_says_so()
    {
        var ex = await Assert.ThrowsAsync<ValidationException>(() => Send(TestData.CreateNote(technical: 15)));

        Assert.Equal("Scores.technical", Assert.Single(ex.Errors).PropertyName);
        _notes.Verify(n => n.AddAsync(It.IsAny<InterviewNote>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Contains(PipelineLog, m => m.StartsWith("Handling CreateInterviewNoteCommand"));
        Assert.Contains(PipelineLog, m => m.Contains("rejected by validation") && m.Contains("handler was NOT executed"));
        Assert.DoesNotContain(PipelineLog, m => m.StartsWith("Handled CreateInterviewNoteCommand"));
        Assert.True(ExceptionLogging.IsLogged(ex)); // глобальний обробник не дублюватиме запис
    }

    [Fact]
    public async Task Valid_command_reaches_the_handler_once()
    {
        var id = await Send(TestData.CreateNote());

        Assert.True(ObjectId.TryParse(id, out _));
        _notes.Verify(n => n.AddAsync(It.Is<InterviewNote>(x => x.Id.ToString() == id), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Contains(PipelineLog, m => m.StartsWith("Handled CreateInterviewNoteCommand") && m.Contains(id));
    }

    [Fact]
    public async Task Requests_with_personal_data_are_logged_without_payload()
    {
        await Send(TestData.CreateResume());

        var line = Assert.Single(PipelineLog, m => m.StartsWith("Handling CreateResumeCommand"));
        Assert.Contains("payload hidden", line);
        Assert.DoesNotContain(PipelineLog, m => m.Contains("demo.candidate@example.com"));
    }

    [Fact]
    public void Behaviors_run_in_the_registered_order()
    {
        var behaviors = _provider.CreateScope().ServiceProvider
            .GetServices<IPipelineBehavior<CreateResumeCommand, string>>()
            .Select(b => b.GetType().GetGenericTypeDefinition())
            .ToList();

        Assert.Equal(
            [typeof(LoggingBehavior<,>), typeof(UnhandledExceptionBehavior<,>), typeof(ValidationBehavior<,>), typeof(PerformanceBehavior<,>)],
            behaviors);
    }

    [Fact]
    public async Task Queries_are_validated_too_and_missing_documents_become_NotFound()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Send(new GetResumeByIdQuery("bad-id")));
        _resumeQueries.Verify(q => q.GetByIdAsync(It.IsAny<ObjectId>(), It.IsAny<CancellationToken>()), Times.Never);

        await Assert.ThrowsAsync<NotFoundException>(() => Send(new GetResumeByIdQuery(ObjectId.GenerateNewId().ToString())));
    }

    [Fact]
    public async Task Stale_If_Match_version_is_a_conflict_and_nothing_is_saved()
    {
        var note = TestData.Note();
        note.BumpVersion(); // у БД уже версія 1
        _notes.Setup(n => n.GetByIdAsync(note.Id, It.IsAny<CancellationToken>())).ReturnsAsync(note);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Send(new UpdateInterviewNoteCommand
        {
            Id = note.Id.ToString(),
            ExpectedVersion = 0,
            Round = 1,
            Stage = InterviewStage.Final,
            Scores = new Dictionary<string, double> { ["technical"] = 9 },
            Recommendation = Recommendation.Hire
        }));

        Assert.Equal(ConflictException.VersionConflict, ex.ErrorCode);
        _notes.Verify(n => n.UpdateAsync(It.IsAny<InterviewNote>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resume_referenced_by_notes_cannot_be_deleted()
    {
        var id = ObjectId.GenerateNewId();
        _notes.Setup(n => n.CountByResumeAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(2);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Send(new DeleteResumeCommand(id.ToString(), null)));

        Assert.Equal("resume_has_interview_notes", ex.ErrorCode);
        _resumes.Verify(r => r.DeleteAsync(It.IsAny<ObjectId>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Unexpected_exceptions_are_logged_with_the_request_name_and_rethrown()
    {
        _notes.Setup(n => n.AddAsync(It.IsAny<InterviewNote>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Send(TestData.CreateNote()));

        Assert.True(ExceptionLogging.IsLogged(ex));
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("while handling CreateInterviewNoteCommand"));
    }
}
