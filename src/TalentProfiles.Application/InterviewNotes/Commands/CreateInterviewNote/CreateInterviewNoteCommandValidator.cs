using TalentProfiles.Application.Common.Validation;
using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.InterviewNotes.Commands.CreateInterviewNote;

public sealed class CreateInterviewNoteCommandValidator : AbstractValidator<CreateInterviewNoteCommand>
{
    public CreateInterviewNoteCommandValidator(IResumeRepository resumes, IInterviewNoteRepository notes)
    {
        RuleFor(x => x.ApplicationId).GreaterThan(0);
        RuleFor(x => x.ResumeId).MustBeObjectId();
        RuleFor(x => x.VacancyId).GreaterThan(0);
        RuleFor(x => x.VacancyTitle).NotEmpty().MaximumLength(InterviewNote.MaxVacancyTitleLength);
        RuleFor(x => x.Interviewer).NotNull().SetValidator(new InterviewerInputValidator());
        Include(new InterviewAssessmentValidator<CreateInterviewNoteCommand>());

        // Асинхронні правила із запитом до MongoDB виконуються лише тоді, коли коректні поля, від яких вони
        // залежать (валідний ObjectId, додатний applicationId, раунд у діапазоні), — інакше запит до БД безглуздий.
        RuleFor(x => x.ResumeId)
            .MustAsync(async (id, ct) => await resumes.ExistsAsync(ObjectId.Parse(id), ct))
            .WithMessage("Resume '{PropertyValue}' does not exist.")
            .When(x => ObjectId.TryParse(x.ResumeId, out _));

        // Один запис на раунд заявки. Від гонки двох одночасних запитів захищає unique-індекс
        // ux_notes_application_round: другий отримає 409 (MongoWriteException DuplicateKey).
        RuleFor(x => x.Round)
            .MustAsync(async (command, round, ct) => !await notes.ExistsAsync(command.ApplicationId, round, ct))
            .WithMessage(x => $"Round {x.Round} of application {x.ApplicationId} already has an interview note.")
            .When(x => x.ApplicationId > 0 && x.Round is >= InterviewNote.MinRound and <= InterviewNote.MaxRound);
    }
}
