using Dapper;
using Recruitment.Dal.Infrastructure;
using Recruitment.Dal.Repositories.Interfaces;
using Recruitment.Domain.Models;

namespace Recruitment.Dal.Repositories.Dapper;

/// <summary>Dapper-репозиторій агрегату «Кандидат».</summary>
public sealed class CandidateRepository : BaseDapperRepository<Candidate>, ICandidateRepository
{
    public CandidateRepository(DbSession session) : base(session) { }

    protected override string TableName => "Candidates";

    protected override string SelectColumns =>
        "Id, Email, FullName, Phone, Source, CreatedAt, CreatedBy, UpdatedAt, UpdatedBy, IsDeleted, [RowVersion]";

    protected override string InsertSql => """
        INSERT dbo.Candidates (Email, FullName, Phone, Source, CreatedBy)
        VALUES (@Email, @FullName, @Phone, @Source, @CreatedBy);
        SELECT CAST(SCOPE_IDENTITY() AS BIGINT);
        """;

    public Task<Candidate?> GetWithProfileAsync(long id, CancellationToken cancellationToken = default)
    {
        // Multi-mapping: один рядок результату -> Candidate + CandidateProfile.
        // splitOn = "CandidateId": колонки, починаючи з p.CandidateId, ідуть у профіль.
        const string sql = """
            SELECT c.Id, c.Email, c.FullName, c.Phone, c.Source, c.CreatedAt, c.CreatedBy,
                   c.UpdatedAt, c.UpdatedBy, c.IsDeleted, c.[RowVersion],
                   p.CandidateId, p.Headline, p.LinkedInUrl, p.ExpectedSalary, p.Currency,
                   p.ReadyToRelocate, p.NoticePeriodDays
            FROM   dbo.Candidates c
            LEFT JOIN dbo.CandidateProfiles p ON p.CandidateId = c.Id
            WHERE  c.Id = @Id AND c.IsDeleted = 0;
            """;

        return Session.RunAsync(async (connection, transaction) =>
        {
            var rows = await connection.QueryAsync<Candidate, CandidateProfile?, Candidate>(
                Command(sql, new { Id = id }, transaction, System.Data.CommandType.Text, cancellationToken),
                (candidate, profile) =>
                {
                    candidate.Profile = profile;
                    return candidate;
                },
                splitOn: "CandidateId");

            return rows.SingleOrDefault();
        }, cancellationToken);
    }

    public async Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default) =>
        await ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.Candidates WHERE Email = @Email AND IsDeleted = 0;",
            new { Email = email }, cancellationToken) > 0;

    public async Task<bool> UpdateAsync(Candidate candidate, CancellationToken cancellationToken = default) =>
        await ExecuteAsync("""
            UPDATE dbo.Candidates
            SET    FullName  = @FullName,
                   Phone     = @Phone,
                   Source    = @Source,
                   UpdatedAt = SYSUTCDATETIME(),
                   UpdatedBy = @UpdatedBy
            WHERE  Id = @Id AND IsDeleted = 0 AND [RowVersion] = @RowVersion;
            """, candidate, cancellationToken) > 0;

    public Task AddProfileAsync(CandidateProfile profile, CancellationToken cancellationToken = default) =>
        ExecuteAsync("""
            INSERT dbo.CandidateProfiles
                   (CandidateId, Headline, LinkedInUrl, ExpectedSalary, Currency, ReadyToRelocate, NoticePeriodDays)
            VALUES (@CandidateId, @Headline, @LinkedInUrl, @ExpectedSalary, @Currency, @ReadyToRelocate, @NoticePeriodDays);
            """, profile, cancellationToken);

    public async Task<bool> UpdateProfileAsync(CandidateProfile profile, CancellationToken cancellationToken = default) =>
        await ExecuteAsync("""
            UPDATE dbo.CandidateProfiles
            SET    Headline         = @Headline,
                   LinkedInUrl      = @LinkedInUrl,
                   ExpectedSalary   = @ExpectedSalary,
                   Currency         = @Currency,
                   ReadyToRelocate  = @ReadyToRelocate,
                   NoticePeriodDays = @NoticePeriodDays,
                   UpdatedAt        = SYSUTCDATETIME()
            WHERE  CandidateId = @CandidateId;
            """, profile, cancellationToken) > 0;

    public async Task<bool> HasActiveApplicationsAsync(long candidateId, CancellationToken cancellationToken = default) =>
        await ExecuteScalarAsync<int>("""
            SELECT COUNT(1) FROM dbo.Applications
            WHERE  CandidateId = @CandidateId AND IsDeleted = 0
              AND  Status NOT IN (N'Hired', N'Rejected', N'Withdrawn');
            """, new { CandidateId = candidateId }, cancellationToken) > 0;
}
