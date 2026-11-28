using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using TalentProfiles.Application.Common.Models;
using TalentProfiles.Application.Resumes;
using TalentProfiles.Application.Resumes.Commands.AddResumeSkill;
using TalentProfiles.Application.Resumes.Commands.CreateResume;
using TalentProfiles.Application.Resumes.Commands.DeleteResume;
using TalentProfiles.Application.Resumes.Commands.RemoveResumeSkill;
using TalentProfiles.Application.Resumes.Commands.UpdateResume;
using TalentProfiles.Application.Resumes.Queries.GetResumeById;
using TalentProfiles.Application.Resumes.Queries.GetResumesList;
using TalentProfiles.Application.Resumes.Queries.GetTopSkills;
using TalentProfiles.Domain.Enums;
using TalentProfiles.WebApi.Contracts;
using TalentProfiles.WebApi.Http;

namespace TalentProfiles.WebApi.Controllers;

/// <summary>Резюме кандидатів (колекція <c>resumes</c>).</summary>
[Route("api/resumes")]
public sealed class ResumesController(IMapper mapper) : ApiControllerBase
{
    /// <summary>Список резюме з фільтрами й курсорною пагінацією (нові спочатку).</summary>
    /// <param name="skill">Навичка, точна назва (наприклад, <c>C#</c>).</param>
    /// <param name="minYears">Мінімальний досвід у навичці <paramref name="skill"/>, років.</param>
    /// <param name="search">Повнотекстовий пошук по заголовку й опису.</param>
    /// <param name="source">Джерело кандидата.</param>
    /// <param name="tag">Тег.</param>
    /// <param name="after">Курсор — <c>nextCursor</c> з попередньої сторінки.</param>
    /// <param name="limit">Розмір сторінки, 1–100.</param>
    /// <param name="ct">Токен скасування.</param>
    [HttpGet]
    [ProducesResponseType<CursorPage<ResumeSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CursorPage<ResumeSummaryDto>>> GetList(
        [FromQuery] string? skill, [FromQuery] int? minYears, [FromQuery] string? search,
        [FromQuery] CandidateSource? source, [FromQuery] string? tag, [FromQuery] string? after,
        [FromQuery] int limit = 20, CancellationToken ct = default) =>
        Ok(await Sender.Send(new GetResumesListQuery(skill, minYears, search, source, tag, after, limit), ct));

    /// <summary>Повне резюме. Версія документа — у заголовку ETag.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType<ResumeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ResumeDto>> GetById(string id, CancellationToken ct)
    {
        var resume = await Sender.Send(new GetResumeByIdQuery(id), ct);
        SetETag(resume.Version);
        return Ok(resume);
    }

    /// <summary>Топ навичок серед кандидатів (aggregation pipeline).</summary>
    [HttpGet("stats/top-skills")]
    [ProducesResponseType<IReadOnlyList<SkillStatDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SkillStatDto>>> GetTopSkills([FromQuery] int limit = 10,
        CancellationToken ct = default) =>
        Ok(await Sender.Send(new GetTopSkillsQuery(limit), ct));

    /// <summary>Створити резюме. 201 + Location з рядковим ObjectId.</summary>
    [HttpPost]
    [ProducesResponseType<CreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreatedResponse>> Create(CreateResumeCommand command, CancellationToken ct)
    {
        var id = await Sender.Send(command, ct);
        Response.Headers.ETag = ETags.Format(0);
        return CreatedAtAction(nameof(GetById), new { id }, new CreatedResponse(id));
    }

    /// <summary>Оновити «шапку» резюме. If-Match: ETag з GET — захист від втрати одночасних змін.</summary>
    [HttpPut("{id}")]
    [ProducesResponseType<ResumeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ResumeDto>> Update(string id, UpdateResumeRequest request,
        [FromHeader(Name = ETags.IfMatchHeader)] string? ifMatch, CancellationToken ct)
    {
        var command = mapper.Map<UpdateResumeCommand>(request) with { Id = id, ExpectedVersion = ExpectedVersion(ifMatch) };
        var resume = await Sender.Send(command, ct);
        SetETag(resume.Version);
        return Ok(resume);
    }

    /// <summary>Додати навичку.</summary>
    [HttpPost("{id}/skills")]
    [ProducesResponseType<ResumeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ResumeDto>> AddSkill(string id, AddSkillRequest request,
        [FromHeader(Name = ETags.IfMatchHeader)] string? ifMatch, CancellationToken ct)
    {
        var command = mapper.Map<AddResumeSkillCommand>(request) with
        {
            ResumeId = id, ExpectedVersion = ExpectedVersion(ifMatch)
        };
        var resume = await Sender.Send(command, ct);
        SetETag(resume.Version);
        return Ok(resume);
    }

    /// <summary>Прибрати навичку (останню прибрати не можна).</summary>
    [HttpDelete("{id}/skills/{skillName}")]
    [ProducesResponseType<ResumeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ResumeDto>> RemoveSkill(string id, string skillName,
        [FromHeader(Name = ETags.IfMatchHeader)] string? ifMatch, CancellationToken ct)
    {
        var resume = await Sender.Send(new RemoveResumeSkillCommand(id, skillName, ExpectedVersion(ifMatch)), ct);
        SetETag(resume.Version);
        return Ok(resume);
    }

    /// <summary>Видалити резюме (409, якщо на нього посилаються нотатки співбесід).</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(string id, [FromHeader(Name = ETags.IfMatchHeader)] string? ifMatch,
        CancellationToken ct)
    {
        await Sender.Send(new DeleteResumeCommand(id, ExpectedVersion(ifMatch)), ct);
        return NoContent();
    }
}
