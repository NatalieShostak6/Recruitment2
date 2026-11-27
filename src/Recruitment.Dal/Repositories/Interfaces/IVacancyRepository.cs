using Recruitment.Domain.Models;

namespace Recruitment.Dal.Repositories.Interfaces;

/// <summary>
/// Локальна копія довідника вакансій. Реалізація — ЧИСТИЙ ADO.NET і свідомо
/// НЕ успадковує Generic Repository: Id приходить ззовні (без IDENTITY), а мета
/// репозиторію — показати SqlCommand / параметри / SqlDataReader без Dapper.
/// </summary>
public interface IVacancyRepository
{
    Task<Vacancy?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Читання з блокуванням UPDLOCK до кінця транзакції (песимістична конкурентність):
    /// серіалізує конкурентні операції над однією вакансією.
    /// </summary>
    Task<Vacancy?> GetByIdForUpdateAsync(long id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Vacancy>> GetAllAsync(bool onlyOpen, CancellationToken cancellationToken = default);

    Task AddAsync(Vacancy vacancy, CancellationToken cancellationToken = default);

    Task<bool> UpdateAsync(Vacancy vacancy, CancellationToken cancellationToken = default);

    /// <summary>Закриває відкриту вакансію. false — вакансія вже закрита або відсутня.</summary>
    Task<bool> CloseAsync(long id, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default);

    Task<bool> HasActiveApplicationsAsync(long vacancyId, CancellationToken cancellationToken = default);
}
