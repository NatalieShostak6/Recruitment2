using System.Data;
using Dapper;
using Recruitment.Dal.Infrastructure;
using Recruitment.Dal.Repositories.Interfaces;
using Recruitment.Domain.Models;

namespace Recruitment.Dal.Repositories.Dapper;

/// <summary>Dapper-репозиторій оферів. Ключ — ApplicationId (PK = FK), м'якого видалення немає.</summary>
public sealed class OfferRepository : BaseDapperRepository<Offer>, IOfferRepository
{
    public OfferRepository(DbSession session) : base(session) { }

    protected override string TableName => "Offers";

    protected override string KeyColumn => "ApplicationId";

    protected override bool SupportsSoftDelete => false;

    protected override string SelectColumns =>
        "ApplicationId, Salary, Currency, StartDate, Status, SentAt, RespondedAt, CreatedAt, CreatedBy, UpdatedAt, UpdatedBy";

    protected override string InsertSql => """
        INSERT dbo.Offers (ApplicationId, Salary, Currency, StartDate, Status, SentAt, CreatedBy)
        VALUES (@ApplicationId, @Salary, @Currency, @StartDate, @Status, @SentAt, @CreatedBy);
        SELECT @ApplicationId;
        """;

    public Task CreateViaProcedureAsync(long applicationId, decimal salary, DateTime startDate, string currency,
        string actor, CancellationToken cancellationToken = default)
    {
        var parameters = new DynamicParameters();
        parameters.Add("@ApplicationId", applicationId, DbType.Int64);
        parameters.Add("@Salary", salary, DbType.Decimal, precision: 18, scale: 2);
        parameters.Add("@StartDate", startDate.Date, DbType.Date);
        parameters.Add("@Currency", currency, DbType.AnsiStringFixedLength, size: 3);
        parameters.Add("@ActorLogin", actor, DbType.String, size: 100);

        return ExecuteAsync("dbo.usp_Offer_Create", parameters, cancellationToken, CommandType.StoredProcedure);
    }

    public async Task<bool> UpdateStatusAsync(long applicationId, string newStatus, string actor,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync("""
            UPDATE dbo.Offers
            SET    Status      = @Status,
                   RespondedAt = CASE WHEN @Status IN (N'Accepted', N'Declined') THEN SYSUTCDATETIME() ELSE RespondedAt END,
                   UpdatedAt   = SYSUTCDATETIME(),
                   UpdatedBy   = @Actor
            WHERE  ApplicationId = @ApplicationId;
            """, new { ApplicationId = applicationId, Status = newStatus, Actor = actor }, cancellationToken) > 0;
}
