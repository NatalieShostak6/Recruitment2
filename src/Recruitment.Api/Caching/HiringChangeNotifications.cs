using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;
using Recruitment.Domain.Exceptions;
using Recruitment.ServiceDefaults.Caching;

namespace Recruitment.Api.Caching;

/// <summary>
/// Ключі даних Hiring, які кешують ІНШІ сервіси (Aggregator: картка заявки, воронка вакансії). Самі заявки Hiring не
/// кешує: їх статуси змінюються постійно (кеш більше заважав би, ніж допомагав), а картки кандидатів містять
/// персональні дані — копії в спільному Redis їм ні до чого.
/// </summary>
public static class HiringCacheKeys
{
    public static string Application(long id) => $"hiring:application:{id}";

    /// <summary>Склад/статуси заявок на вакансію змінилися (нова заявка, зміна етапу, найм з авто-відмовами).</summary>
    public static string VacancyApplications(long vacancyId) => $"hiring:vacancy:{vacancyId}:applications";
}

/// <summary>
/// Декоратор <see cref="IApplicationService"/>: після кожної зміни заявки публікує інвалідацію через Redis pub/sub
/// (<see cref="ITwoLevelCache.InvalidateAsync"/>), щоб Aggregator одразу прибрав агреговані відповіді з цими даними,
/// а не чекав завершення їх TTL. Читання проходять без змін.
/// </summary>
public sealed class ApplicationChangeNotifier(IApplicationService inner, ITwoLevelCache cache) : IApplicationService
{
    public Task<PagedResultDto<ApplicationBoardItemDto>> SearchAsync(ApplicationSearchQuery query,
        CancellationToken cancellationToken) =>
        inner.SearchAsync(query, cancellationToken);

    public Task<ApplicationDetailsDto> GetByIdAsync(long id, CancellationToken cancellationToken) =>
        inner.GetByIdAsync(id, cancellationToken);

    public async Task<ApplicationDetailsDto> CreateAsync(CreateApplicationDto dto, CancellationToken cancellationToken)
    {
        var created = await inner.CreateAsync(dto, cancellationToken);
        await NotifyAsync("ApplicationCreated", created.VacancyId, created.Id);
        return created;
    }

    public async Task<ApplicationDetailsDto> UpdateAsync(long id, UpdateApplicationDto dto,
        CancellationToken cancellationToken)
    {
        var updated = await inner.UpdateAsync(id, dto, cancellationToken);
        await NotifyAsync("ApplicationScoreChanged", updated.VacancyId, id);
        return updated;
    }

    // Операції нижче не повертають вакансію — її знаходимо до запису (заодно 404 для неіснуючої заявки — той самий,
    // що дав би сервіс). Один додатковий SELECT на запис: записів на порядки менше, ніж читань агрегованих даних.

    public Task DeleteAsync(long id, CancellationToken cancellationToken) =>
        WithVacancyAsync(id, "ApplicationDeleted", () => inner.DeleteAsync(id, cancellationToken), cancellationToken);

    public Task ChangeStatusAsync(long id, ChangeStatusDto dto, CancellationToken cancellationToken) =>
        WithVacancyAsync(id, "ApplicationStatusChanged", () => inner.ChangeStatusAsync(id, dto, cancellationToken),
            cancellationToken);

    public async Task<OfferDto> CreateOfferAsync(long id, CreateOfferDto dto, CancellationToken cancellationToken)
    {
        OfferDto? offer = null;
        await WithVacancyAsync(id, "OfferCreated", async () => offer = await inner.CreateOfferAsync(id, dto, cancellationToken),
            cancellationToken);
        return offer!;
    }

    public async Task<HireResultDto> HireAsync(long id, HireDto dto, CancellationToken cancellationToken)
    {
        var result = await inner.HireAsync(id, dto, cancellationToken);
        // Найм змінює й інші заявки на вакансію: їх автоматично переведено в Rejected.
        await NotifyAsync("CandidateHired", result.VacancyId, [id, .. result.AutoRejectedApplicationIds]);
        return result;
    }

    private async Task WithVacancyAsync(long applicationId, string reason, Func<Task> write,
        CancellationToken cancellationToken)
    {
        var vacancyId = (await inner.GetByIdAsync(applicationId, cancellationToken)).VacancyId;
        try
        {
            await write();
        }
        catch (Exception exception) when (exception is not DomainException)
        {
            // Збій не через бізнес-правило (обрив з'єднання, скасування) — зміна могла вже зберегтися.
            await NotifyAsync(reason, vacancyId, applicationId);
            throw;
        }

        await NotifyAsync(reason, vacancyId, applicationId);
    }

    /// <summary>Дані вже змінено — CancellationToken.None: інвалідацію не скасовує навіть розірване з'єднання.</summary>
    private Task NotifyAsync(string reason, long vacancyId, params long[] applicationIds) =>
        cache.InvalidateAsync(
            [.. applicationIds.Select(HiringCacheKeys.Application), HiringCacheKeys.VacancyApplications(vacancyId)],
            reason, CancellationToken.None);
}
