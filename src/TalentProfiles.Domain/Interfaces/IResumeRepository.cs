using MongoDB.Bson;
using TalentProfiles.Domain.Entities;

namespace TalentProfiles.Domain.Interfaces;

/// <summary>
/// Репозиторій агрегату <see cref="Resume"/> — сторона ЗАПИСУ (CQRS). Реалізація — в Infrastructure (MongoDB).
/// Читання для API (проєкції, фільтри, пагінація, агрегації) — окремий інтерфейс <c>IResumeQueries</c> в Application.
/// </summary>
public interface IResumeRepository
{
    Task<Resume?> GetByIdAsync(ObjectId id, CancellationToken ct = default);

    Task<bool> ExistsAsync(ObjectId id, CancellationToken ct = default);

    /// <summary>Чи має кандидат резюме (правило «одне резюме на кандидата»; у БД його гарантує unique-індекс).</summary>
    Task<bool> ExistsForCandidateAsync(long candidateId, CancellationToken ct = default);

    Task AddAsync(Resume resume, CancellationToken ct = default);

    /// <summary>
    /// Оптимістична конкурентність: документ замінюється, лише якщо в БД досі та версія, з якою його прочитали.
    /// Інакше — <see cref="Exceptions.ConflictException"/>.
    /// </summary>
    Task UpdateAsync(Resume resume, CancellationToken ct = default);

    /// <summary>
    /// Видаляє резюме. <paramref name="expectedVersion"/> (з If-Match) — видалити лише цю версію.
    /// Повертає false, якщо документа немає; кидає ConflictException, якщо версія інша.
    /// </summary>
    Task<bool> DeleteAsync(ObjectId id, int? expectedVersion, CancellationToken ct = default);
}
