using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.Resumes.Commands.CreateResume;

/// <summary>Створити резюме кандидата. Повертає Id (рядковий ObjectId) нового документа.</summary>
/// <param name="CandidateId">Id кандидата з HiringDb (логічне посилання без FK). Одне резюме на кандидата.</param>
/// <param name="CandidateFullName">Денормалізоване ім'я кандидата (власник — HiringDb).</param>
/// <param name="CandidateEmail">Необов'язковий email.</param>
/// <param name="Source">Website, Referral, LinkedIn, JobBoard або Event.</param>
/// <param name="Headline">Заголовок резюме (бере участь у повнотекстовому пошуку з вагою 5).</param>
/// <param name="Summary">Короткий опис (повнотекстовий пошук, вага 1).</param>
/// <param name="Contact">Телефон, місто й посилання.</param>
/// <param name="Skills">Щонайменше одна навичка; назви унікальні.</param>
/// <param name="Tags">Теги (зберігаються в нижньому регістрі без повторів).</param>
public sealed record CreateResumeCommand(
    long CandidateId,
    string CandidateFullName,
    string? CandidateEmail,
    CandidateSource Source,
    string? Headline,
    string? Summary,
    ContactInput? Contact,
    IReadOnlyList<SkillInput> Skills,
    IReadOnlyList<string>? Tags) : ICommand<string>, IContainsPersonalData;

public sealed class CreateResumeCommandHandler(IResumeRepository resumes)
    : IRequestHandler<CreateResumeCommand, string>
{
    public async Task<string> Handle(CreateResumeCommand command, CancellationToken cancellationToken)
    {
        var resume = new Resume(
            command.CandidateId,
            command.CandidateFullName,
            command.Source,
            command.Skills.Select(s => s.ToValueObject()),
            string.IsNullOrWhiteSpace(command.CandidateEmail) ? null : new Email(command.CandidateEmail),
            command.Headline,
            command.Summary,
            command.Contact?.ToValueObject(),
            command.Tags);

        await resumes.AddAsync(resume, cancellationToken);
        return resume.Id.ToString();
    }
}
