using TalentProfiles.Application.Common;
using TalentProfiles.Application.Common.Validation;
using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.InterviewNotes.Commands.AddInterviewComment;

/// <summary>Додати коментар у вкладений масив <c>comments</c> нотатки.</summary>
public sealed record AddInterviewCommentCommand : ICommand<InterviewNoteDto>
{
    public string NoteId { get; init; } = "";
    public int? ExpectedVersion { get; init; }
    public string Author { get; init; } = "";
    public string Text { get; init; } = "";
}

public sealed class AddInterviewCommentCommandHandler(IInterviewNoteRepository notes, IMapper mapper)
    : IRequestHandler<AddInterviewCommentCommand, InterviewNoteDto>
{
    public async Task<InterviewNoteDto> Handle(AddInterviewCommentCommand command, CancellationToken cancellationToken)
    {
        var note = await notes.GetByIdAsync(ObjectId.Parse(command.NoteId), cancellationToken)
                   ?? throw new NotFoundException(nameof(InterviewNote), command.NoteId);
        Concurrency.EnsureVersion(note, command.ExpectedVersion, nameof(InterviewNote));

        note.AddComment(command.Author, command.Text);

        await notes.UpdateAsync(note, cancellationToken);
        return mapper.Map<InterviewNoteDto>(note);
    }
}

public sealed class AddInterviewCommentCommandValidator : AbstractValidator<AddInterviewCommentCommand>
{
    public AddInterviewCommentCommandValidator()
    {
        RuleFor(x => x.NoteId).MustBeObjectId();
        RuleFor(x => x.ExpectedVersion).MustBeValidVersion();
        RuleFor(x => x.Author).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Text).NotEmpty().MaximumLength(Comment.MaxTextLength);
    }
}
