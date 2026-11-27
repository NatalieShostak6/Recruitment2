using System.Data;
using Dapper;
using Recruitment.Dal.Infrastructure;
using Recruitment.Dal.Repositories.Interfaces;

namespace Recruitment.Dal.Repositories.Dapper;

/// <summary>
/// Спільний CRUD на Dapper. Імена таблиць і колонок — КОНСТАНТИ похідних класів
/// (не вхідні дані), тому їх підстановка в текст SQL безпечна; усі значення
/// передаються лише параметрами (@Id, @Email ...) — жодної конкатенації вводу (OWASP).
/// Використовуються лише асинхронні методи Dapper.
/// </summary>
public abstract class BaseDapperRepository<T> : IGenericRepository<T> where T : class
{
    protected BaseDapperRepository(DbSession session)
    {
        Session = session;
    }

    protected DbSession Session { get; }

    /// <summary>Ім'я таблиці (схема dbo).</summary>
    protected abstract string TableName { get; }

    /// <summary>Перелік колонок для SELECT.</summary>
    protected abstract string SelectColumns { get; }

    /// <summary>INSERT, що повертає новий ключ (SELECT CAST(SCOPE_IDENTITY() AS BIGINT) тощо).</summary>
    protected abstract string InsertSql { get; }

    protected virtual string KeyColumn => "Id";

    /// <summary>Таблиця має колонку IsDeleted (м'яке видалення).</summary>
    protected virtual bool SupportsSoftDelete => true;

    private string NotDeletedFilter => SupportsSoftDelete ? " AND IsDeleted = 0" : string.Empty;

    public virtual Task<T?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        QuerySingleOrDefaultAsync<T>(
            $"SELECT {SelectColumns} FROM dbo.{TableName} WHERE {KeyColumn} = @Id{NotDeletedFilter};",
            new { Id = id }, cancellationToken);

    public virtual Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default) =>
        QueryAsync<T>(
            $"SELECT {SelectColumns} FROM dbo.{TableName} WHERE 1 = 1{NotDeletedFilter} ORDER BY {KeyColumn};",
            null, cancellationToken);

    public virtual Task<long> AddAsync(T entity, CancellationToken cancellationToken = default) =>
        ExecuteScalarAsync<long>(InsertSql, entity, cancellationToken);

    public virtual async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var sql = SupportsSoftDelete
            ? $"UPDATE dbo.{TableName} SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME() WHERE {KeyColumn} = @Id AND IsDeleted = 0;"
            : $"DELETE FROM dbo.{TableName} WHERE {KeyColumn} = @Id;";

        return await ExecuteAsync(sql, new { Id = id }, cancellationToken) > 0;
    }

    // ---------- Обгортки над Dapper: поточна транзакція + CancellationToken + трансляція помилок ----------

    protected Task<IReadOnlyList<TResult>> QueryAsync<TResult>(string sql, object? param,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text) =>
        Session.RunAsync<IReadOnlyList<TResult>>(async (connection, transaction) =>
            (await connection.QueryAsync<TResult>(Command(sql, param, transaction, commandType, cancellationToken))).AsList(),
            cancellationToken);

    protected Task<TResult?> QuerySingleOrDefaultAsync<TResult>(string sql, object? param,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text) =>
        Session.RunAsync((connection, transaction) =>
            connection.QuerySingleOrDefaultAsync<TResult>(Command(sql, param, transaction, commandType, cancellationToken)),
            cancellationToken);

    protected Task<int> ExecuteAsync(string sql, object? param,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text) =>
        Session.RunAsync((connection, transaction) =>
            connection.ExecuteAsync(Command(sql, param, transaction, commandType, cancellationToken)),
            cancellationToken);

    protected Task<TResult> ExecuteScalarAsync<TResult>(string sql, object? param,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text) =>
        Session.RunAsync(async (connection, transaction) =>
            (await connection.ExecuteScalarAsync<TResult>(Command(sql, param, transaction, commandType, cancellationToken)))!,
            cancellationToken);

    protected CommandDefinition Command(string sql, object? param, IDbTransaction? transaction,
        CommandType commandType, CancellationToken cancellationToken) =>
        new(sql, param, transaction, Session.CommandTimeout, commandType, cancellationToken: cancellationToken);
}
