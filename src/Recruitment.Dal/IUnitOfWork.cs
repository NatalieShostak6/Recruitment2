using System.Data;
using Recruitment.Dal.Repositories.Interfaces;

namespace Recruitment.Dal;

/// <summary>
/// Unit of Work: одне з'єднання на scope, транзакція з обраним рівнем ізоляції,
/// спільна для всіх репозиторіїв, гарантований Commit або Rollback
/// (аналог IUnitOfWork з eShop, Ordering.Domain/SeedWork).
/// </summary>
public interface IUnitOfWork
{
    ICandidateRepository Candidates { get; }
    IVacancyRepository Vacancies { get; }
    IApplicationRepository Applications { get; }
    IOfferRepository Offers { get; }

    bool HasActiveTransaction { get; }

    Task BeginTransactionAsync(IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);

    Task CommitAsync(CancellationToken cancellationToken = default);

    Task RollbackAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Виконує дію в транзакції: Commit, якщо дія завершилась успішно, інакше Rollback і повторний throw.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);
}
