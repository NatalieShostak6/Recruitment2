using System.Data;

namespace Recruitment.Dal;

public static class UnitOfWorkExtensions
{
    /// <summary>Варіант <see cref="IUnitOfWork.ExecuteInTransactionAsync{T}"/> для дій без результату.</summary>
    public static Task ExecuteInTransactionAsync(this IUnitOfWork unitOfWork,
        Func<CancellationToken, Task> action,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await action(ct);
            return true;
        }, isolationLevel, cancellationToken);
}
