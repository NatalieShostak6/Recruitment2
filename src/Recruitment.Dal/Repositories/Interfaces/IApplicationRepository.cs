using Recruitment.Domain.Models;

namespace Recruitment.Dal.Repositories.Interfaces;

/// <summary>Агрегат «Заявка» (Applications + ApplicationStageHistory). Реалізація — Dapper.</summary>
public interface IApplicationRepository : IGenericRepository<JobApplication>
{
    /// <summary>Заявка з історією етапів і офером ОДНИМ запитом (JOIN + multi-mapping).</summary>
    Task<JobApplication?> GetWithDetailsAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Пошук через usp_Application_Search (CommandType.StoredProcedure).</summary>
    Task<PagedResult<ApplicationBoardItem>> SearchAsync(ApplicationSearchFilter filter, CancellationToken cancellationToken = default);

    /// <summary>
    /// Зміна статусу через usp_Application_ChangeStatus (CommandType.StoredProcedure):
    /// процедура перевіряє статусну машину, оновлює Applications і пише ApplicationStageHistory.
    /// </summary>
    Task<StatusChangeResult> ChangeStatusAsync(long id, string newStatus, string actor, string? note,
        CancellationToken cancellationToken = default);

    Task AddHistoryAsync(StageHistoryEntry entry, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(long candidateId, long vacancyId, CancellationToken cancellationToken = default);

    /// <summary>Активні (нетермінальні) заявки на вакансію.</summary>
    Task<IReadOnlyList<JobApplication>> GetActiveByVacancyAsync(long vacancyId, CancellationToken cancellationToken = default);

    Task<bool> UpdateScoreAsync(long id, byte? score, string actor, CancellationToken cancellationToken = default);
}
