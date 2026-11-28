using TalentProfiles.Application.Common.Validation;
using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.InterviewNotes.Commands.DeleteInterviewNote;

/// <summary>Видалити нотатку; з If-Match — лише якщо версія в БД збігається.</summary>
public sealed record DeleteInterviewNoteCommand(string Id, int? ExpectedVersion) : ICommand;

public sealed class DeleteInterviewNoteCommandHandler(IInterviewNoteRepository notes)
    : IRequestHandler<DeleteInterviewNoteCommand>
{
    public async Task Handle(DeleteInterviewNoteCommand command, CancellationToken cancellationToken)
    {
        if (!await notes.DeleteAsync(ObjectId.Parse(command.Id), command.ExpectedVersion, cancellationToken))
        {
            throw new NotFoundException(nameof(InterviewNote), command.Id);
        }
    }
}

public sealed class DeleteInterviewNoteCommandValidator : AbstractValidator<DeleteInterviewNoteCommand>
{
    public DeleteInterviewNoteCommandValidator()
    {
        RuleFor(x => x.Id).MustBeObjectId();
        RuleFor(x => x.ExpectedVersion).MustBeValidVersion();
    }
}
