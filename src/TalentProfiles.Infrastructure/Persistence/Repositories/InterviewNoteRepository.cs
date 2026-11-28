using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Infrastructure.Persistence.Repositories;

internal sealed class InterviewNoteRepository(MongoDbContext context)
    : MongoRepository<InterviewNote>(context.InterviewNotes), IInterviewNoteRepository
{
    // Індекс ux_notes_application_round { applicationId: 1, round: 1 } покриває цей запит повністю.
    public Task<bool> ExistsAsync(long applicationId, int round, CancellationToken ct = default) =>
        Collection.Find(n => n.ApplicationId == applicationId && n.Round == round).AnyAsync(ct);

    // Індекс ix_notes_resume_createdAt { resumeId: 1, createdAt: -1 }.
    public Task<long> CountByResumeAsync(ObjectId resumeId, CancellationToken ct = default) =>
        Collection.CountDocumentsAsync(n => n.ResumeId == resumeId, cancellationToken: ct);
}
