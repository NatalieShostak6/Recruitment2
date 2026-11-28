using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using VacancyCatalog.Api.Infrastructure;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;
using VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Api.Controllers;

/// <summary>Довідник навичок і зворотний бік M:N «навичка → вакансії».</summary>
[ApiController]
[Route("api/skills")]
public sealed class SkillsController(ISkillService service) : ControllerBase
{
    /// <summary>Усі навички за алфавітом, опційно за категорією.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SkillDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SkillDto>>> GetAll([FromQuery] SkillCategory? category,
        CancellationToken cancellationToken) =>
        Ok(await service.GetAllAsync(category, cancellationToken));

    [HttpGet("{id:long}")]
    [ProducesResponseType<SkillDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SkillDto>> GetById(long id, CancellationToken cancellationToken) =>
        Ok(await service.GetByIdAsync(id, cancellationToken));

    /// <summary>Додає навичку до довідника.</summary>
    /// <response code="409">Навичка з такою назвою вже є.</response>
    [HttpPost]
    [ProducesResponseType<SkillDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SkillDto>> Create(CreateSkillDto input,
        [FromServices] IValidator<CreateSkillDto> validator, CancellationToken cancellationToken)
    {
        if (!await this.TryValidateAsync(validator, input, cancellationToken))
        {
            return ValidationProblem(ModelState);
        }

        var created = await service.CreateAsync(input, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>
    /// Вакансії, що вимагають навичку (LINQ to Entities через проміжну сутність VacancySkill):
    /// фільтри за її власними полями RequiredLevel, IsMandatory, AddedAt.
    /// </summary>
    [HttpGet("{id:long}/vacancies")]
    [ProducesResponseType<IReadOnlyList<VacancySkillMatchDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<VacancySkillMatchDto>>> GetVacancies(long id,
        [FromQuery] SkillVacanciesQuery query, [FromServices] IValidator<SkillVacanciesQuery> validator,
        CancellationToken cancellationToken)
    {
        if (!await this.TryValidateAsync(validator, query, cancellationToken))
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await service.GetVacanciesAsync(id, query, cancellationToken));
    }
}
