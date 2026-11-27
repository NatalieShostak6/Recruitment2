using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Recruitment.Dal.Infrastructure;

/// <summary>
/// Сесія доступу до БД: ОДНЕ з'єднання на scope (HTTP-запит) і поточна транзакція.
/// Репозиторії отримують саме сесію — з'єднання та доступ до транзакції, а не рядок підключення.
/// Транзакцією керує лише <see cref="UnitOfWork"/>.
/// </summary>
public sealed class DbSession : IAsyncDisposable, IDisposable
{
    private readonly ISqlConnectionFactory _connectionFactory;
    private readonly ILogger<DbSession> _logger;
    private SqlConnection? _connection;

    public DbSession(ISqlConnectionFactory connectionFactory, IOptions<DatabaseOptions> options, ILogger<DbSession> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
        CommandTimeout = options.Value.CommandTimeoutSeconds;
    }

    /// <summary>Таймаут команд (с) для ADO.NET і Dapper.</summary>
    public int CommandTimeout { get; }

    /// <summary>Поточна транзакція (null — команди виконуються в режимі autocommit).</summary>
    public SqlTransaction? Transaction { get; internal set; }

    public async Task<SqlConnection> GetOpenConnectionAsync(CancellationToken cancellationToken)
    {
        _connection ??= _connectionFactory.Create();

        if (_connection.State == ConnectionState.Broken)
        {
            await _connection.CloseAsync();
        }

        if (_connection.State != ConnectionState.Open)
        {
            await _connection.OpenAsync(cancellationToken);
        }

        return _connection;
    }

    /// <summary>
    /// Виконує дію з відкритим з'єднанням і поточною транзакцією; керовані помилки SQL
    /// (THROW 500xx, UNIQUE) перетворюються на доменні винятки.
    /// </summary>
    public async Task<T> RunAsync<T>(
        Func<SqlConnection, SqlTransaction?, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            var connection = await GetOpenConnectionAsync(cancellationToken);
            return await operation(connection, Transaction);
        }
        catch (SqlException ex) when (SqlErrorTranslator.TryTranslate(ex, out var domainException))
        {
            // Логуємо лише номер помилки й тип винятку — без рядка підключення та параметрів.
            _logger.LogWarning("SQL error {SqlErrorNumber} translated to {ExceptionType}",
                ex.Number, domainException!.GetType().Name);
            throw domainException;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Transaction is not null)
        {
            await Transaction.DisposeAsync();
            Transaction = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }

    public void Dispose()
    {
        Transaction?.Dispose();
        Transaction = null;
        _connection?.Dispose();
        _connection = null;
    }
}
