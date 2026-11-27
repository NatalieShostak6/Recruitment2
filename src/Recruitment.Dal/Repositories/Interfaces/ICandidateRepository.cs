using Recruitment.Domain.Models;

namespace Recruitment.Dal.Repositories.Interfaces;

/// <summary>Агрегат «Кандидат» (Candidates + CandidateProfiles). Реалізація — Dapper.</summary>
public interface ICandidateRepository : IGenericRepository<Candidate>
{
    /// <summary>Кандидат разом із профілем: JOIN + Dapper multi-mapping.</summary>
    Task<Candidate?> GetWithProfileAsync(long id, CancellationToken cancellationToken = default);

    Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Оптимістичне оновлення: WHERE RowVersion = @RowVersion.
    /// false — запис змінив хтось інший (або його немає).
    /// </summary>
    Task<bool> UpdateAsync(Candidate candidate, CancellationToken cancellationToken = default);

    Task AddProfileAsync(CandidateProfile profile, CancellationToken cancellationToken = default);

    Task<bool> UpdateProfileAsync(CandidateProfile profile, CancellationToken cancellationToken = default);

    Task<bool> HasActiveApplicationsAsync(long candidateId, CancellationToken cancellationToken = default);
}
