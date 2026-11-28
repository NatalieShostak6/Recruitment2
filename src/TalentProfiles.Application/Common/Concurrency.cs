using TalentProfiles.Domain.Common;

namespace TalentProfiles.Application.Common;

/// <summary>
/// Перевірка If-Match до зміни сутності. Клієнт прочитав версію N (ETag) і хоче змінити саме її.
/// Якщо в БД уже інша версія, запит відхиляється з 409 ще до виклику доменного методу. Гонку між
/// читанням і записом усередині одного запиту ловить сам репозиторій (фільтр за version у ReplaceOne).
/// </summary>
internal static class Concurrency
{
    public static void EnsureVersion(BaseEntity entity, int? expectedVersion, string resource)
    {
        if (expectedVersion is not null && entity.Version != expectedVersion)
        {
            throw new ConflictException(
                $"{resource} '{entity.Id}' has version {entity.Version}, but version {expectedVersion} was expected. " +
                "Reload it and retry.",
                ConflictException.VersionConflict);
        }
    }
}
