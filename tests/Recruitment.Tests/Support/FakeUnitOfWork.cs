using System.Data;
using Moq;
using Recruitment.Dal;
using Recruitment.Dal.Repositories.Interfaces;

namespace Recruitment.Tests.Support;

/// <summary>
/// Unit of Work для unit-тестів: репозиторії — моки, транзакція лише фіксує, чим вона завершилась.
/// </summary>
public sealed class FakeUnitOfWork : IUnitOfWork
{
    public Mock<ICandidateRepository> CandidatesMock { get; } = new(MockBehavior.Strict);
    public Mock<IVacancyRepository> VacanciesMock { get; } = new(MockBehavior.Strict);
    public Mock<IApplicationRepository> ApplicationsMock { get; } = new(MockBehavior.Strict);
    public Mock<IOfferRepository> OffersMock { get; } = new(MockBehavior.Strict);

    public ICandidateRepository Candidates => CandidatesMock.Object;
    public IVacancyRepository Vacancies => VacanciesMock.Object;
    public IApplicationRepository Applications => ApplicationsMock.Object;
    public IOfferRepository Offers => OffersMock.Object;

    public bool HasActiveTransaction { get; private set; }
    public int Commits { get; private set; }
    public int Rollbacks { get; private set; }
    public IsolationLevel? LastIsolationLevel { get; private set; }

    public Task BeginTransactionAsync(IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default)
    {
        HasActiveTransaction = true;
        LastIsolationLevel = isolationLevel;
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken cancellationToken = default)
    {
        HasActiveTransaction = false;
        Commits++;
        return Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        HasActiveTransaction = false;
        Rollbacks++;
        return Task.CompletedTask;
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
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
            await RollbackAsync(cancellationToken);
            throw;
        }
    }
}
