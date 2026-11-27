using System.Data;
using Dapper;
using Recruitment.Dal.Infrastructure;
using Recruitment.Dal.Repositories.Interfaces;
using Recruitment.Domain.Models;

namespace Recruitment.Dal.Repositories.Dapper;

/// <summary>Dapper-репозиторій агрегату «Заявка».</summary>
public sealed class ApplicationRepository : BaseDapperRepository<JobApplication>, IApplicationRepository
{
    public ApplicationRepository(DbSession session) : base(session) { }

    protected override string TableName => "Applications";

    protected override string SelectColumns =>
        "Id, CandidateId, VacancyId, VacancyTitle, CompanyName, Status, Score, AppliedAt, ClosedAt, " +
        "CreatedAt, CreatedBy, UpdatedAt, UpdatedBy, IsDeleted";

    // VacancyTitle / CompanyName — знімок із локальної копії довідника на момент подання.
    protected override string InsertSql => """
        INSERT dbo.Applications (CandidateId, VacancyId, VacancyTitle, CompanyName, Status, CreatedBy)
        VALUES (@CandidateId, @VacancyId, @VacancyTitle, @CompanyName, @Status, @CreatedBy);
        SELECT CAST(SCOPE_IDENTITY() AS BIGINT);
        """;

    public Task<JobApplication?> GetWithDetailsAsync(long id, CancellationToken cancellationToken = default)
    {
        // Multi-mapping трьох типів одним запитом: заявка + N рядків історії + 0..1 офер.
        // splitOn "Id,ApplicationId": h.Id починає історію, o.ApplicationId — офер.
        const string sql = """
            SELECT a.Id, a.CandidateId, a.VacancyId, a.VacancyTitle, a.CompanyName, a.Status, a.Score,
                   a.AppliedAt, a.ClosedAt, a.CreatedAt, a.CreatedBy, a.UpdatedAt, a.UpdatedBy, a.IsDeleted,
                   h.Id, h.FromStatus, h.ToStatus, h.ChangedAt, h.ChangedBy, h.Note,
                   o.ApplicationId, o.Salary, o.Currency, o.StartDate, o.Status, o.SentAt, o.RespondedAt,
                   o.CreatedAt, o.CreatedBy, o.UpdatedAt, o.UpdatedBy
            FROM   dbo.Applications a
            LEFT JOIN dbo.ApplicationStageHistory h ON h.ApplicationId = a.Id
            LEFT JOIN dbo.Offers                  o ON o.ApplicationId = a.Id
            WHERE  a.Id = @Id AND a.IsDeleted = 0
            ORDER  BY h.ChangedAt, h.Id;
            """;

        return Session.RunAsync(async (connection, transaction) =>
        {
            JobApplication? result = null;

            await connection.QueryAsync<JobApplication, StageHistoryEntry?, Offer?, JobApplication>(
                Command(sql, new { Id = id }, transaction, CommandType.Text, cancellationToken),
                (application, history, offer) =>
                {
                    result ??= application;
                    if (history is not null)
                    {
                        history.ApplicationId = result.Id;
                        result.History.Add(history);
                    }
                    result.Offer ??= offer;
                    return result;
                },
                splitOn: "Id,ApplicationId");

            return result;
        }, cancellationToken);
    }

    public Task<PagedResult<ApplicationBoardItem>> SearchAsync(ApplicationSearchFilter filter,
        CancellationToken cancellationToken = default) =>
        Session.RunAsync(async (connection, transaction) =>
        {
            var parameters = new DynamicParameters();
            parameters.Add("@VacancyId", filter.VacancyId, DbType.Int64);
            parameters.Add("@Status", filter.Status, DbType.String, size: 20);
            parameters.Add("@Search", filter.Search, DbType.String, size: 100);
            parameters.Add("@Page", filter.Page, DbType.Int32);
            parameters.Add("@PageSize", filter.PageSize, DbType.Int32);

            var items = (await connection.QueryAsync<ApplicationBoardItem>(Command(
                "dbo.usp_Application_Search", parameters, transaction, CommandType.StoredProcedure,
                cancellationToken))).AsList();

            var total = items.Count > 0 ? items[0].TotalCount : 0;
            return new PagedResult<ApplicationBoardItem>(items, filter.Page, filter.PageSize, total);
        }, cancellationToken);

    public async Task<StatusChangeResult> ChangeStatusAsync(long id, string newStatus, string actor, string? note,
        CancellationToken cancellationToken = default)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@ApplicationId", id, DbType.Int64);
        parameters.Add("@NewStatus", newStatus, DbType.String, size: 20);
        parameters.Add("@ActorLogin", actor, DbType.String, size: 100);
        parameters.Add("@Note", note, DbType.String, size: 500);

        // Помилки процедури (THROW 50001/50002/50003) DbSession перетворює на доменні винятки.
        var result = await QuerySingleOrDefaultAsync<StatusChangeRow>(
            "dbo.usp_Application_ChangeStatus", parameters, cancellationToken, CommandType.StoredProcedure);

        return new StatusChangeResult(result!.ApplicationId, result.PreviousStatus, result.CurrentStatus);
    }

    public Task AddHistoryAsync(StageHistoryEntry entry, CancellationToken cancellationToken = default) =>
        ExecuteAsync("""
            INSERT dbo.ApplicationStageHistory (ApplicationId, FromStatus, ToStatus, ChangedBy, Note)
            VALUES (@ApplicationId, @FromStatus, @ToStatus, @ChangedBy, @Note);
            """, entry, cancellationToken);

    public async Task<bool> ExistsAsync(long candidateId, long vacancyId, CancellationToken cancellationToken = default) =>
        await ExecuteScalarAsync<int>("""
            SELECT COUNT(1) FROM dbo.Applications
            WHERE  CandidateId = @CandidateId AND VacancyId = @VacancyId AND IsDeleted = 0;
            """, new { CandidateId = candidateId, VacancyId = vacancyId }, cancellationToken) > 0;

    public Task<IReadOnlyList<JobApplication>> GetActiveByVacancyAsync(long vacancyId,
        CancellationToken cancellationToken = default) =>
        QueryAsync<JobApplication>($"""
            SELECT {SelectColumns}
            FROM   dbo.Applications
            WHERE  VacancyId = @VacancyId AND IsDeleted = 0
              AND  Status NOT IN (N'Hired', N'Rejected', N'Withdrawn')
            ORDER  BY Id;
            """, new { VacancyId = vacancyId }, cancellationToken);

    public async Task<bool> UpdateScoreAsync(long id, byte? score, string actor,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync("""
            UPDATE dbo.Applications
            SET    Score = @Score, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @Actor
            WHERE  Id = @Id AND IsDeleted = 0;
            """, new { Id = id, Score = score, Actor = actor }, cancellationToken) > 0;

    private sealed record StatusChangeRow(long ApplicationId, string PreviousStatus, string CurrentStatus);
}
