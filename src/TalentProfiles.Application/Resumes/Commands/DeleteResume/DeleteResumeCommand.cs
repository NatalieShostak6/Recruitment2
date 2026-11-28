using TalentProfiles.Application.Common.Validation;
using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.Resumes.Commands.DeleteResume;

/// <summary>
/// Видалити резюме. Заборонено (409), поки на нього посилаються нотатки співбесід: у MongoDB немає FK,
/// тож цілісність посилань <c>interviewNotes.resumeId</c> перевіряє застосунок.
/// </summary>
public sealed record DeleteResumeCommand(string Id, int? ExpectedVersion) : ICommand;

public sealed class DeleteResumeCommandHandler(IResumeRepository resumes, IInterviewNoteRepository notes)
    : IRequestHandler<DeleteResumeCommand>
{
    public async Task Handle(DeleteResumeCommand command, CancellationToken cancellationToken)
    {
        var id = ObjectId.Parse(command.Id);

        var notesCount = await notes.CountByResumeAsync(id, cancellationToken);
        if (notesCount > 0)
        {
            throw new ConflictException(
                $"Resume '{command.Id}' is referenced by {notesCount} interview note(s); delete them first.",
                "resume_has_interview_notes");
        }

        if (!await resumes.DeleteAsync(id, command.ExpectedVersion, cancellationToken))
        {
            throw new NotFoundException(nameof(Resume), command.Id);
        }
    }
}

public sealed class DeleteResumeCommandValidator : AbstractValidator<DeleteResumeCommand>
{
    public DeleteResumeCommandValidator()
    {
        RuleFor(x => x.Id).MustBeObjectId();
        RuleFor(x => x.ExpectedVersion).MustBeValidVersion();
    }
}
