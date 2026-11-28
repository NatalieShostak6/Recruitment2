using TalentProfiles.Domain.Interfaces;

namespace TalentProfiles.Infrastructure.Persistence.Repositories;

internal sealed class ResumeRepository(MongoDbContext context)
    : MongoRepository<Resume>(context.Resumes), IResumeRepository
{
    public Task<bool> ExistsAsync(ObjectId id, CancellationToken ct = default) =>
        Collection.Find(IdFilter(id)).AnyAsync(ct);

    // Типізований фільтр: r.CandidateId → поле candidateId за BsonClassMap. Працює індекс ux_resumes_candidateId.
    public Task<bool> ExistsForCandidateAsync(long candidateId, CancellationToken ct = default) =>
        Collection.Find(r => r.CandidateId == candidateId).AnyAsync(ct);
}
