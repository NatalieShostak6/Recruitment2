using TalentProfiles.Application.Common;
using TalentProfiles.Application.Common.Validation;
using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.InterviewNotes.Commands.UpdateInterviewNote;

/// <summary>
/// Переоцінити раунд: номер раунду, етап, оцінки й рекомендація. <see cref="ExpectedVersion"/> — з If-Match.
/// Унікальність (applicationId, round) тут перевіряє вже unique-індекс MongoDB: перенесення нотатки на
/// зайнятий раунд повертає 409 через MongoWriteException DuplicateKey.
/// </summary>
public sealed record UpdateInterviewNoteCommand : ICommand<InterviewNoteDto>, IInterviewAssessment
{
    public string Id { get; init; } = "";
    public int? ExpectedVersion { get; init; }
    public int Round { get; init; }
    public InterviewStage Stage { get; init; }
    public IReadOnlyDictionary<string, double> Scores { get; init; } = new Dictionary<string, double>();
    public Recommendation Recommendation { get; init; }
}

public sealed class UpdateInterviewNoteCommandHandler(IInterviewNoteRepository notes, IMapper mapper)
    : IRequestHandler<UpdateInterviewNoteCommand, InterviewNoteDto>
{
    public async Task<InterviewNoteDto> Handle(UpdateInterviewNoteCommand command, CancellationToken cancellationToken)
    {
        var note = await notes.GetByIdAsync(ObjectId.Parse(command.Id), cancellationToken)
                   ?? throw new NotFoundException(nameof(InterviewNote), command.Id);
        Concurrency.EnsureVersion(note, command.ExpectedVersion, nameof(InterviewNote));

        note.Reassess(command.Round, command.Stage, new InterviewScores(command.Scores), command.Recommendation);

        await notes.UpdateAsync(note, cancellationToken);
        return mapper.Map<InterviewNoteDto>(note);
    }
}

public sealed class UpdateInterviewNoteCommandValidator : AbstractValidator<UpdateInterviewNoteCommand>
{
    public UpdateInterviewNoteCommandValidator()
    {
        RuleFor(x => x.Id).MustBeObjectId();
        RuleFor(x => x.ExpectedVersion).MustBeValidVersion();
        Include(new InterviewAssessmentValidator<UpdateInterviewNoteCommand>());
    }
}
