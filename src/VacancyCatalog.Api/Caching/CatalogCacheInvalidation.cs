using Recruitment.ServiceDefaults.Caching;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Api.Caching;

/// <summary>
/// Запис + інвалідація: спершу зміна в базі (SaveChanges всередині BLL), потім — синхронно, до відповіді клієнтові —
/// видалення застарілих копій з L1 і Redis та повідомлення інших екземплярів (pub/sub). Наступне читання піде в базу
/// й отримає свіжі дані.
/// </summary>
internal static class CatalogCacheInvalidation
{
    /// <summary>
    /// Операцію відхилено до запису (не знайдено, порушене правило, конфлікт, невалідні дані) — база не змінилась,
    /// кеш чистити не треба. Будь-яка інша помилка (обрив з'єднання, скасування) могла статися ПІСЛЯ SaveChanges —
    /// тоді безпечніше прибрати копії.
    /// </summary>
    public static bool IsRejected(Exception exception) =>
        exception is EntityNotFoundException or DomainException or ConflictException or ValidationException
            or FluentValidation.ValidationException;

    public static async Task<T> WriteAsync<T>(Func<Task<T>> write, Func<Task> invalidate)
    {
        try
        {
            var result = await write();
            await invalidate();
            return result;
        }
        catch (Exception exception) when (!IsRejected(exception))
        {
            await invalidate();
            throw;
        }
    }

    public static Task WriteAsync(Func<Task> write, Func<Task> invalidate) =>
        WriteAsync(async () =>
        {
            await write();
            return true;
        }, invalidate);

    /// <summary>Картки вакансій + усі сторінки стрічки. Дані вже змінено — CancellationToken.None.</summary>
    public static async Task VacanciesChangedAsync(this ITwoLevelCache cache, IReadOnlyCollection<long> vacancyIds,
        string reason)
    {
        await cache.InvalidateAsync(vacancyIds.Select(CatalogCache.Vacancy).ToList(), reason, CancellationToken.None);
        await cache.BumpVersionAsync(CatalogCache.VacancyListVersion, reason, CancellationToken.None);
    }
}
