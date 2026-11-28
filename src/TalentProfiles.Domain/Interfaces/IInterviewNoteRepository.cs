using MongoDB.Bson;
using TalentProfiles.Domain.Entities;

namespace TalentProfiles.Domain.Interfaces;

/// <summary>Репозиторій агрегату <see cref="InterviewNote"/> — сторона запису (CQRS). Реалізація — в Infrastructure.</summary>
public interface IInterviewNoteRepository
{
    Task<InterviewNote?> GetByIdAsync(ObjectId id, CancellationToken ct = default);

    /// <summary>Чи вже є нотатка цього раунду цієї заявки (у БД правило гарантує unique-індекс).</summary>
    Task<bool> ExistsAsync(long applicationId, int round, CancellationToken ct = default);

    /// <summary>Скільки нотаток посилається на резюме — щоб не залишити «висячих» посилань при видаленні.</summary>
    Task<long> CountByResumeAsync(ObjectId resumeId, CancellationToken ct = default);

    Task AddAsync(InterviewNote note, CancellationToken ct = default);

    /// <summary>Заміна документа з перевіркою версії; при розбіжності — ConflictException.</summary>
    Task UpdateAsync(InterviewNote note, CancellationToken ct = default);

    /// <summary>False — документа немає; ConflictException — версія не збігається з очікуваною.</summary>
    Task<bool> DeleteAsync(ObjectId id, int? expectedVersion, CancellationToken ct = default);
}
