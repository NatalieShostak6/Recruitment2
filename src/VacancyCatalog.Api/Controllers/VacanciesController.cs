using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using VacancyCatalog.Api.Infrastructure;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;

namespace VacancyCatalog.Api.Controllers;

/// <summary>Каталог вакансій: стрічка з фільтрами, картка, створення і бізнес-операції.</summary>
[ApiController]
[Route("api/vacancies")]
public sealed class VacanciesController(IVacancyService service) : ControllerBase
{
    /// <summary>Стрічка вакансій з пагінацією, фільтрацією та сортуванням (виконуються в SQL).</summary>
    /// <remarks>
    /// Приклад: <c>GET /api/vacancies?page=2&amp;pageSize=5&amp;workMode=Remote&amp;skill=Docker&amp;sortBy=salary&amp;sortDir=desc</c>.
    /// Метадані — у тілі (totalCount, totalPages, hasNext...) і в заголовках X-Total-Count, X-Total-Pages, Link.
    /// </remarks>
    [HttpGet]
    [ProducesResponseType<PagedResult<VacancyListItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<VacancyListItemDto>>> GetList([FromQuery] VacancyQuery query,
        [FromServices] IValidator<VacancyQuery> validator, CancellationToken cancellationToken)
    {
        if (!await this.TryValidateAsync(validator, query, cancellationToken))
        {
            return ValidationProblem(ModelState);
        }

        var page = await service.GetListAsync(query, cancellationToken);
        Response.AddPaginationHeaders(page);
        return Ok(page);
    }

    /// <summary>Картка вакансії (eager loading: компанія, відділ, навички — одним запитом).</summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType<VacancyDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<VacancyDetailsDto>> GetById(long id, CancellationToken cancellationToken) =>
        Ok(await service.GetByIdAsync(id, cancellationToken));

    /// <summary>Створює вакансію-чернетку.</summary>
    /// <response code="201">Створено; заголовок Location веде на картку.</response>
    /// <response code="400">Некоректні дані або неіснуюча компанія/відділ/навичка.</response>
    /// <response code="409">Вакансія з таким slug уже існує.</response>
    [HttpPost]
    [ProducesResponseType<VacancyDetailsDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<VacancyDetailsDto>> Create(CreateVacancyDto input,
        [FromServices] IValidator<CreateVacancyDto> validator, CancellationToken cancellationToken)
    {
        if (!await this.TryValidateAsync(validator, input, cancellationToken))
        {
            return ValidationProblem(ModelState);
        }

        var created = await service.CreateAsync(input, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Оновлює опис вакансії (назва, відділ, рівень, формат, місто).</summary>
    [HttpPut("{id:long}")]
    [ProducesResponseType<VacancyDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<VacancyDetailsDto>> Update(long id, UpdateVacancyDto input,
        [FromServices] IValidator<UpdateVacancyDto> validator, CancellationToken cancellationToken)
    {
        if (!await this.TryValidateAsync(validator, input, cancellationToken))
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await service.UpdateAsync(id, input, cancellationToken));
    }

    /// <summary>Змінює зарплатну вилку (правило сутності: межі додатні, мінімум ≤ максимум).</summary>
    [HttpPut("{id:long}/salary")]
    [ProducesResponseType<VacancyDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<VacancyDetailsDto>> ChangeSalary(long id, ChangeSalaryDto input,
        [FromServices] IValidator<ChangeSalaryDto> validator, CancellationToken cancellationToken)
    {
        if (!await this.TryValidateAsync(validator, input, cancellationToken))
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await service.ChangeSalaryAsync(id, input, cancellationToken));
    }

    /// <summary>Публікує вакансію (потрібна хоча б одна навичка).</summary>
    /// <response code="409">Вакансія вже відкрита або не має навичок.</response>
    [HttpPost("{id:long}/publish")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Publish(long id, CancellationToken cancellationToken)
    {
        await service.PublishAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>Закриває вакансію.</summary>
    /// <response code="409">Вакансія вже закрита.</response>
    [HttpPost("{id:long}/close")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Close(long id, CancellationToken cancellationToken)
    {
        await service.CloseAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>Додає вимогу до навички (рядок проміжної таблиці M:N з власними полями).</summary>
    /// <response code="409">Навичка вже є у вакансії.</response>
    [HttpPost("{id:long}/skills")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AddSkill(long id, AddVacancySkillDto input,
        [FromServices] IValidator<AddVacancySkillDto> validator, CancellationToken cancellationToken)
    {
        if (!await this.TryValidateAsync(validator, input, cancellationToken))
        {
            return ValidationProblem(ModelState);
        }

        await service.AddSkillAsync(id, input, cancellationToken);
        return NoContent();
    }

    /// <summary>Прибирає навичку з вакансії.</summary>
    [HttpDelete("{id:long}/skills/{skillId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveSkill(long id, long skillId, CancellationToken cancellationToken)
    {
        await service.RemoveSkillAsync(id, skillId, cancellationToken);
        return NoContent();
    }

    /// <summary>М'яко видаляє вакансію (slug звільняється).</summary>
    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await service.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
