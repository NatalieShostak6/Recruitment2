using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.InterviewNotes.Commands.CreateInterviewNote;

/// <summary>Записати нотатку за раунд співбесіди. Повертає Id (рядковий ObjectId).</summary>
/// <param name="ApplicationId">Id заявки з HiringDb (логічне посилання без FK).</param>
/// <param name="ResumeId">Id резюме в цій базі — має існувати.</param>
/// <param name="VacancyId">Id вакансії з VacancyCatalogDb.</param>
/// <param name="VacancyTitle">Денормалізована назва вакансії.</param>
/// <param name="Round">Номер раунду 1–10; пара (applicationId, round) унікальна.</param>
/// <param name="Stage">Screening, Technical або Final.</param>
/// <param name="Interviewer">Хто проводив співбесіду.</param>
/// <param name="Scores">Оцінки за критеріями, кожна 0–10, наприклад { "technical": 9, "communication": 8 }.</param>
/// <param name="Recommendation">StrongHire (лише з total ≥ 8), Hire, Hold або NoHire.</param>
public sealed record CreateInterviewNoteCommand(
    long ApplicationId,
    string ResumeId,
    long VacancyId,
    string VacancyTitle,
    int Round,
    InterviewStage Stage,
    InterviewerInput Interviewer,
    IReadOnlyDictionary<string, double> Scores,
    Recommendation Recommendation) : ICommand<string>, IInterviewAssessment;

public sealed class CreateInterviewNoteCommandHandler(IInterviewNoteRepository notes)
    : IRequestHandler<CreateInterviewNoteCommand, string>
{
    public async Task<string> Handle(CreateInterviewNoteCommand command, CancellationToken cancellationToken)
    {
        var note = new InterviewNote(
            command.ApplicationId,
            ObjectId.Parse(command.ResumeId),
            command.VacancyId,
            command.VacancyTitle,
            command.Round,
            command.Stage,
            command.Interviewer.ToValueObject(),
            new InterviewScores(command.Scores),
            command.Recommendation);

        await notes.AddAsync(note, cancellationToken);
        return note.Id.ToString();
    }
}
