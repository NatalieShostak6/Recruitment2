using TalentProfiles.Application.Common;
using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Application.Resumes.Commands.UpdateResume;

/// <summary>
/// Оновити «шапку» резюме (ім'я, email, заголовок, опис, контакти, теги). Навички змінюються окремими командами.
/// <see cref="ExpectedVersion"/> приходить із заголовка If-Match: якщо документ уже змінили, повертається 409.
/// </summary>
public sealed record UpdateResumeCommand : ICommand<ResumeDto>, IContainsPersonalData
{
    public string Id { get; init; } = "";
    public int? ExpectedVersion { get; init; }
    public string CandidateFullName { get; init; } = "";
    public string? CandidateEmail { get; init; }
    public string? Headline { get; init; }
    public string? Summary { get; init; }
    public ContactInput? Contact { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
}

public sealed class UpdateResumeCommandHandler(IResumeRepository resumes, IMapper mapper)
    : IRequestHandler<UpdateResumeCommand, ResumeDto>
{
    public async Task<ResumeDto> Handle(UpdateResumeCommand command, CancellationToken cancellationToken)
    {
        var resume = await resumes.GetByIdAsync(ObjectId.Parse(command.Id), cancellationToken)
                     ?? throw new NotFoundException(nameof(Resume), command.Id);
        Concurrency.EnsureVersion(resume, command.ExpectedVersion, nameof(Resume));

        resume.UpdateProfile(
            command.CandidateFullName,
            string.IsNullOrWhiteSpace(command.CandidateEmail) ? null : new Email(command.CandidateEmail),
            command.Headline,
            command.Summary,
            command.Contact?.ToValueObject(),
            command.Tags);

        await resumes.UpdateAsync(resume, cancellationToken); // ReplaceOne з фільтром за версією
        return mapper.Map<ResumeDto>(resume);
    }
}
