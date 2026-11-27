using Recruitment.Domain.Models;

namespace Recruitment.Dal.Repositories.Interfaces;

/// <summary>Офери (ключ — ApplicationId, зв'язок 1:1 із заявкою). Реалізація — Dapper.</summary>
public interface IOfferRepository : IGenericRepository<Offer>
{
    /// <summary>
    /// Створення офера через usp_Offer_Create (CommandType.StoredProcedure):
    /// Offers + Applications.Status = 'Offer' + запис історії.
    /// </summary>
    Task CreateViaProcedureAsync(long applicationId, decimal salary, DateTime startDate, string currency,
        string actor, CancellationToken cancellationToken = default);

    Task<bool> UpdateStatusAsync(long applicationId, string newStatus, string actor,
        CancellationToken cancellationToken = default);
}
