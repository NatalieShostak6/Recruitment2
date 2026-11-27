using Microsoft.AspNetCore.Mvc;
using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;

namespace Recruitment.Api.Controllers;

/// <summary>Кандидати (агрегат Candidates + CandidateProfiles).</summary>
[ApiController]
[Route("api/candidates")]
[Produces("application/json")]
public sealed class CandidatesController(ICandidateService candidateService) : ControllerBase
{
    /// <summary>Усі кандидати (без м'яко видалених).</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CandidateDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CandidateDto>>> GetAll(CancellationToken cancellationToken) =>
        Ok(await candidateService.GetAllAsync(cancellationToken));

    /// <summary>Кандидат разом із профілем.</summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType<CandidateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CandidateDto>> GetById(long id, CancellationToken cancellationToken) =>
        Ok(await candidateService.GetByIdAsync(id, cancellationToken));

    /// <summary>Створює кандидата й профіль в одній транзакції.</summary>
    /// <response code="201">Створено; заголовок Location вказує на новий ресурс.</response>
    /// <response code="400">Помилка валідації.</response>
    /// <response code="409">Кандидат із таким email уже існує.</response>
    [HttpPost]
    [ProducesResponseType<CandidateDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CandidateDto>> Create(CreateCandidateDto dto, CancellationToken cancellationToken)
    {
        var created = await candidateService.CreateAsync(dto, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Оновлює кандидата (оптимістична конкурентність через rowVersion).</summary>
    /// <response code="409">Запис змінив інший користувач (rowVersion застарів).</response>
    [HttpPut("{id:long}")]
    [ProducesResponseType<CandidateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CandidateDto>> Update(long id, UpdateCandidateDto dto, CancellationToken cancellationToken) =>
        Ok(await candidateService.UpdateAsync(id, dto, cancellationToken));

    /// <summary>М'яко видаляє кандидата (неможливо, якщо є активні заявки).</summary>
    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await candidateService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
