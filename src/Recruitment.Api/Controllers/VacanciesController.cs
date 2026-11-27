using Microsoft.AspNetCore.Mvc;
using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;

namespace Recruitment.Api.Controllers;

/// <summary>Локальна копія довідника вакансій (репозиторій на чистому ADO.NET).</summary>
[ApiController]
[Route("api/vacancies")]
[Produces("application/json")]
public sealed class VacanciesController(IVacancyService vacancyService) : ControllerBase
{
    /// <summary>Вакансії; onlyOpen=true — лише відкриті.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<VacancyDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<VacancyDto>>> GetAll([FromQuery] bool onlyOpen,
        CancellationToken cancellationToken) =>
        Ok(await vacancyService.GetAllAsync(onlyOpen, cancellationToken));

    [HttpGet("{id:long}")]
    [ProducesResponseType<VacancyDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<VacancyDto>> GetById(long id, CancellationToken cancellationToken) =>
        Ok(await vacancyService.GetByIdAsync(id, cancellationToken));

    /// <summary>Додає вакансію з Id каталогу.</summary>
    /// <response code="409">Вакансія з таким Id уже є.</response>
    [HttpPost]
    [ProducesResponseType<VacancyDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<VacancyDto>> Create(CreateVacancyDto dto, CancellationToken cancellationToken)
    {
        var created = await vacancyService.CreateAsync(dto, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Оновлює вакансію (зокрема відкриває/закриває її).</summary>
    [HttpPut("{id:long}")]
    [ProducesResponseType<VacancyDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<VacancyDto>> Update(long id, UpdateVacancyDto dto, CancellationToken cancellationToken) =>
        Ok(await vacancyService.UpdateAsync(id, dto, cancellationToken));

    /// <summary>М'яко видаляє вакансію (неможливо, якщо є активні заявки).</summary>
    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await vacancyService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
