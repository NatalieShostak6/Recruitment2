using Microsoft.AspNetCore.Mvc;
using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;

namespace Recruitment.Api.Controllers;

/// <summary>
/// Заявки та бізнес-операції над ними. Контролер лише приймає DTO, викликає сервіс і повертає
/// статус — жодного SQL і бізнес-правил; помилки перетворює глобальний DomainExceptionHandler.
/// </summary>
[ApiController]
[Route("api/applications")]
[Produces("application/json")]
public sealed class ApplicationsController(IApplicationService applicationService) : ControllerBase
{
    /// <summary>Пошук заявок із фільтрами й пагінацією (usp_Application_Search).</summary>
    [HttpGet]
    [ProducesResponseType<PagedResultDto<ApplicationBoardItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResultDto<ApplicationBoardItemDto>>> Search(
        [FromQuery] ApplicationSearchQuery query, CancellationToken cancellationToken) =>
        Ok(await applicationService.SearchAsync(query, cancellationToken));

    /// <summary>Заявка з історією етапів і офером (один запит, Dapper multi-mapping).</summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType<ApplicationDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApplicationDetailsDto>> GetById(long id, CancellationToken cancellationToken) =>
        Ok(await applicationService.GetByIdAsync(id, cancellationToken));

    /// <summary>Подає заявку (Applications + перший запис історії в одній транзакції).</summary>
    /// <response code="400">Помилка валідації або неіснуючий кандидат/вакансія.</response>
    /// <response code="409">Вакансію закрито або заявка вже існує.</response>
    [HttpPost]
    [ProducesResponseType<ApplicationDetailsDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApplicationDetailsDto>> Create(CreateApplicationDto dto, CancellationToken cancellationToken)
    {
        var created = await applicationService.CreateAsync(dto, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Оновлює оцінку рекрутера.</summary>
    [HttpPut("{id:long}")]
    [ProducesResponseType<ApplicationDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApplicationDetailsDto>> Update(long id, UpdateApplicationDto dto,
        CancellationToken cancellationToken) =>
        Ok(await applicationService.UpdateAsync(id, dto, cancellationToken));

    /// <summary>М'яко видаляє заявку.</summary>
    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await applicationService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>Переводить заявку в новий статус за статусною машиною (usp_Application_ChangeStatus).</summary>
    /// <response code="204">Статус змінено.</response>
    /// <response code="409">Перехід недопустимий.</response>
    [HttpPost("{id:long}/status")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeStatus(long id, ChangeStatusDto dto, CancellationToken cancellationToken)
    {
        await applicationService.ChangeStatusAsync(id, dto, cancellationToken);
        return NoContent();
    }

    /// <summary>Створює й надсилає офер (лише з етапу Interview; usp_Offer_Create).</summary>
    /// <response code="201">Офер створено; Location — заявка з офером.</response>
    /// <response code="409">Заявка не на етапі Interview або офер уже існує.</response>
    [HttpPost("{id:long}/offer")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OfferDto>> CreateOffer(long id, CreateOfferDto dto, CancellationToken cancellationToken)
    {
        var offer = await applicationService.CreateOfferAsync(id, dto, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id }, offer);
    }

    /// <summary>
    /// ТРАНЗАКЦІЙНА операція «Найняти»: офер → Accepted, заявка → Hired (+історія), вакансію закрито,
    /// інші активні заявки на неї → Rejected. Або всі зміни, або жодної.
    /// </summary>
    /// <response code="200">Кандидата найнято; у тілі — перелік змін.</response>
    /// <response code="404">Заявку не знайдено.</response>
    /// <response code="409">Немає офера / офер відхилено / заявка вже Hired / вакансію вже закрито (усе відкочено).</response>
    [HttpPost("{id:long}/hire")]
    [ProducesResponseType<HireResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<HireResultDto>> Hire(long id, HireDto dto, CancellationToken cancellationToken) =>
        Ok(await applicationService.HireAsync(id, dto, cancellationToken));
}
