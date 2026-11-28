using System.Data;
using Microsoft.Data.SqlClient;
using Recruitment.Dal.Infrastructure;
using Recruitment.Dal.Repositories.Interfaces;
using Recruitment.Domain.Models;

namespace Recruitment.Dal.Repositories.AdoNet;

/// <summary>
/// Репозиторій на ЧИСТОМУ ADO.NET (Microsoft.Data.SqlClient): SqlCommand, типізовані
/// SqlParameter, SqlDataReader і ручний мапінг рядка в модель. Свідомо не успадковує
/// Generic Repository. Транзакцію бере з тієї ж сесії, що й Dapper-репозиторії, тому
/// бере участь у спільній транзакції Unit of Work.
/// </summary>
public sealed class VacancyRepository : IVacancyRepository
{
    private const string SelectColumns =
        "Id, Title, CompanyName, DepartmentName, IsOpen, SyncedAt, IsDeleted";

    private readonly DbSession _session;

    public VacancyRepository(DbSession session)
    {
        _session = session;
    }

    public Task<Vacancy?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        ReadSingleAsync($"SELECT {SelectColumns} FROM dbo.Vacancies WHERE Id = @Id AND IsDeleted = 0;",
            id, cancellationToken);

    public Task<Vacancy?> GetByIdForUpdateAsync(long id, CancellationToken cancellationToken = default) =>
        // UPDLOCK утримує рядок до кінця транзакції: друга операція над цією вакансією чекатиме.
        ReadSingleAsync($"SELECT {SelectColumns} FROM dbo.Vacancies WITH (UPDLOCK, ROWLOCK) WHERE Id = @Id AND IsDeleted = 0;",
            id, cancellationToken);

    public Task<IReadOnlyList<Vacancy>> GetAllAsync(bool onlyOpen, CancellationToken cancellationToken = default) =>
        _session.RunAsync<IReadOnlyList<Vacancy>>(async (connection, transaction) =>
        {
            await using var command = CreateCommand(
                $"SELECT {SelectColumns} FROM dbo.Vacancies " +
                "WHERE IsDeleted = 0 AND (@OnlyOpen = 0 OR IsOpen = 1) ORDER BY Id;",
                connection, transaction);
            command.Parameters.Add("@OnlyOpen", SqlDbType.Bit).Value = onlyOpen;

            var result = new List<Vacancy>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                result.Add(Map(reader));
            }

            return result;
        }, cancellationToken);

    public Task AddAsync(Vacancy vacancy, CancellationToken cancellationToken = default) =>
        _session.RunAsync(async (connection, transaction) =>
        {
            await using var command = CreateCommand("""
                INSERT dbo.Vacancies (Id, Title, CompanyName, DepartmentName, IsOpen)
                VALUES (@Id, @Title, @CompanyName, @DepartmentName, @IsOpen);
                """, connection, transaction);
            AddVacancyParameters(command, vacancy);

            return await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);

    public async Task<bool> UpdateAsync(Vacancy vacancy, CancellationToken cancellationToken = default) =>
        await _session.RunAsync(async (connection, transaction) =>
        {
            await using var command = CreateCommand("""
                UPDATE dbo.Vacancies
                SET    Title = @Title, CompanyName = @CompanyName, DepartmentName = @DepartmentName,
                       IsOpen = @IsOpen, SyncedAt = SYSUTCDATETIME()
                WHERE  Id = @Id AND IsDeleted = 0;
                """, connection, transaction);
            AddVacancyParameters(command, vacancy);

            return await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken) > 0;

    public async Task<bool> CloseAsync(long id, CancellationToken cancellationToken = default) =>
        await ExecuteByIdAsync(
            "UPDATE dbo.Vacancies SET IsOpen = 0, SyncedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0 AND IsOpen = 1;",
            id, cancellationToken) > 0;

    public async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default) =>
        await ExecuteByIdAsync(
            "UPDATE dbo.Vacancies SET IsDeleted = 1, IsOpen = 0, SyncedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0;",
            id, cancellationToken) > 0;

    public async Task<bool> HasActiveApplicationsAsync(long vacancyId, CancellationToken cancellationToken = default) =>
        await _session.RunAsync(async (connection, transaction) =>
        {
            await using var command = CreateCommand("""
                SELECT COUNT(1) FROM dbo.Applications
                WHERE  VacancyId = @Id AND IsDeleted = 0
                  AND  Status NOT IN (N'Hired', N'Rejected', N'Withdrawn');
                """, connection, transaction);
            command.Parameters.Add("@Id", SqlDbType.BigInt).Value = vacancyId;

            return (int)(await command.ExecuteScalarAsync(cancellationToken))!;
        }, cancellationToken) > 0;

    // ---------------------------------- helpers ----------------------------------

    private SqlCommand CreateCommand(string sql, SqlConnection connection, SqlTransaction? transaction) =>
        new(sql, connection, transaction) { CommandType = CommandType.Text, CommandTimeout = _session.CommandTimeout };

    private Task<Vacancy?> ReadSingleAsync(string sql, long id, CancellationToken cancellationToken) =>
        _session.RunAsync(async (connection, transaction) =>
        {
            await using var command = CreateCommand(sql, connection, transaction);
            command.Parameters.Add("@Id", SqlDbType.BigInt).Value = id;

            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken);
            return await reader.ReadAsync(cancellationToken) ? Map(reader) : null;
        }, cancellationToken);

    private Task<int> ExecuteByIdAsync(string sql, long id, CancellationToken cancellationToken) =>
        _session.RunAsync(async (connection, transaction) =>
        {
            await using var command = CreateCommand(sql, connection, transaction);
            command.Parameters.Add("@Id", SqlDbType.BigInt).Value = id;
            return await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);

    private static void AddVacancyParameters(SqlCommand command, Vacancy vacancy)
    {
        // Типізовані параметри з розмірами колонок — жодної конкатенації значень у SQL.
        command.Parameters.Add("@Id", SqlDbType.BigInt).Value = vacancy.Id;
        command.Parameters.Add("@Title", SqlDbType.NVarChar, 200).Value = vacancy.Title;
        command.Parameters.Add("@CompanyName", SqlDbType.NVarChar, 200).Value = vacancy.CompanyName;
        command.Parameters.Add("@DepartmentName", SqlDbType.NVarChar, 100).Value =
            (object?)vacancy.DepartmentName ?? DBNull.Value;
        command.Parameters.Add("@IsOpen", SqlDbType.Bit).Value = vacancy.IsOpen;
    }

    private static Vacancy Map(SqlDataReader reader) => new()
    {
        Id = reader.GetInt64(reader.GetOrdinal("Id")),
        Title = reader.GetString(reader.GetOrdinal("Title")),
        CompanyName = reader.GetString(reader.GetOrdinal("CompanyName")),
        DepartmentName = reader.IsDBNull(reader.GetOrdinal("DepartmentName"))
            ? null
            : reader.GetString(reader.GetOrdinal("DepartmentName")),
        IsOpen = reader.GetBoolean(reader.GetOrdinal("IsOpen")),
        SyncedAt = reader.GetDateTime(reader.GetOrdinal("SyncedAt")),
        IsDeleted = reader.GetBoolean(reader.GetOrdinal("IsDeleted"))
    };
}
