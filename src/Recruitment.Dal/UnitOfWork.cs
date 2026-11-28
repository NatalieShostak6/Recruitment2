using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Recruitment.Dal.Infrastructure;
using Recruitment.Dal.Repositories.Interfaces;

namespace Recruitment.Dal;

/// <summary>
/// Реєструється як Scoped: одне з'єднання (<see cref="DbSession"/>) на HTTP-запит.
/// Усі репозиторії отримують ту саму сесію, тому транзакція, відкрита тут,
/// автоматично спільна для ADO.NET- і Dapper-репозиторіїв.
///
/// Рівень ізоляції за замовчуванням — READ COMMITTED (див. README, розділ «Рівень ізоляції»):
/// цілісність критичних операцій забезпечують точкові блокування UPDLOCK
/// (песимістична конкурентність) і ROWVERSION (оптимістична), а не підвищений рівень
/// ізоляції для всієї транзакції, який давав би більше блокувань і ризик взаємоблокувань.
/// </summary>
public sealed class UnitOfWork : IUnitOfWork, IAsyncDisposable
{
    private readonly DbSession _session;
    private readonly ILogger<UnitOfWork> _logger;

    public UnitOfWork(
        DbSession session,
        ICandidateRepository candidates,
        IVacancyRepository vacancies,
        IApplicationRepository applications,
        IOfferRepository offers,
        ILogger<UnitOfWork> logger)
    {
        _session = session;
        _logger = logger;
        Candidates = candidates;
        Vacancies = vacancies;
        Applications = applications;
        Offers = offers;
    }

    public ICandidateRepository Candidates { get; }
    public IVacancyRepository Vacancies { get; }
    public IApplicationRepository Applications { get; }
    public IOfferRepository Offers { get; }

    public bool HasActiveTransaction => _session.Transaction is not null;

    public async Task BeginTransactionAsync(IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default)
    {
        if (_session.Transaction is not null)
        {
            throw new InvalidOperationException("A transaction is already in progress for this unit of work.");
        }

        var connection = await _session.GetOpenConnectionAsync(cancellationToken);
        _session.Transaction = (SqlTransaction)await connection.BeginTransactionAsync(isolationLevel, cancellationToken);
        _logger.LogDebug("Transaction started with isolation level {IsolationLevel}", isolationLevel);
    }

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        var transaction = _session.Transaction
            ?? throw new InvalidOperationException("There is no active transaction to commit.");

        try
        {
            await transaction.CommitAsync(cancellationToken);
            _logger.LogDebug("Transaction committed");
        }
        catch (SqlException ex) when (SqlErrorTranslator.TryTranslate(ex, out var domainException))
        {
            throw domainException!;
        }
        finally
        {
            await transaction.DisposeAsync();
            _session.Transaction = null;
        }
    }

    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        var transaction = _session.Transaction;
        if (transaction is null)
        {
            return;
        }

        try
        {
            // Якщо SQL Server уже відкотив транзакцію сам (XACT_ABORT ON у процедурах),
            // SqlTransaction стає «зомбі»: Connection == null. Тоді Rollback не потрібен.
            if (transaction.Connection is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            _logger.LogInformation("Transaction rolled back");
        }
        catch (Exception ex) when (ex is InvalidOperationException or SqlException)
        {
            // Rollback не повинен маскувати первинну помилку.
            _logger.LogWarning(ex, "Rollback failed; the server has probably already rolled the transaction back");
        }
        finally
        {
            await transaction.DisposeAsync();
            _session.Transaction = null;
        }
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default)
    {
        await BeginTransactionAsync(isolationLevel, cancellationToken);
        try
        {
            var result = await action(cancellationToken);
            await CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            // Rollback не скасовується токеном запиту: інакше при обриві з'єднання клієнтом
            // транзакція могла б лишитися відкритою.
            await RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        // Гарантія: незавершена транзакція ніколи не фіксується неявно.
        if (_session.Transaction is not null)
        {
            await RollbackAsync(CancellationToken.None);
        }
    }
}
