using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using TalentProfiles.Application.Common.Models;
using TalentProfiles.Application.InterviewNotes;
using TalentProfiles.Application.InterviewNotes.Commands.AddInterviewComment;
using TalentProfiles.Application.InterviewNotes.Commands.CreateInterviewNote;
using TalentProfiles.Application.InterviewNotes.Commands.DeleteInterviewNote;
using TalentProfiles.Application.InterviewNotes.Commands.UpdateInterviewNote;
using TalentProfiles.Application.InterviewNotes.Queries.GetInterviewNoteById;
using TalentProfiles.Application.InterviewNotes.Queries.GetInterviewNotesList;
using TalentProfiles.Application.InterviewNotes.Queries.GetVacancyInterviewStats;
using TalentProfiles.Domain.Enums;
using TalentProfiles.WebApi.Contracts;
using TalentProfiles.WebApi.Http;

namespace TalentProfiles.WebApi.Controllers;

/// <summary>Нотатки інтерв'юерів за раундами співбесід (колекція <c>interviewNotes</c>).</summary>
[Route("api/interview-notes")]
public sealed class InterviewNotesController(IMapper mapper) : ApiControllerBase
{
    /// <summary>Список нотаток (нові спочатку) з фільтрами й пагінацією; totalCount рахує MongoDB.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<InterviewNoteSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<InterviewNoteSummaryDto>>> GetList(
        [FromQuery] string? resumeId, [FromQuery] long? applicationId, [FromQuery] long? vacancyId,
        [FromQuery] string? interviewerId, [FromQuery] Recommendation? recommendation,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await Sender.Send(new GetInterviewNotesListQuery(
            resumeId, applicationId, vacancyId, interviewerId, recommendation, page, pageSize), ct));

    /// <summary>Нотатка з оцінками й коментарями. Версія документа — у заголовку ETag.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType<InterviewNoteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InterviewNoteDto>> GetById(string id, CancellationToken ct)
    {
        var note = await Sender.Send(new GetInterviewNoteByIdQuery(id), ct);
        SetETag(note.Version);
        return Ok(note);
    }

    /// <summary>Середня оцінка й рекомендації по вакансіях (aggregation pipeline).</summary>
    [HttpGet("stats/by-vacancy")]
    [ProducesResponseType<IReadOnlyList<VacancyInterviewStatsDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<VacancyInterviewStatsDto>>> GetVacancyStats(CancellationToken ct) =>
        Ok(await Sender.Send(new GetVacancyInterviewStatsQuery(), ct));

    /// <summary>Записати нотатку раунду. 201 + Location; повторний раунд тієї самої заявки — 400.</summary>
    [HttpPost]
    [ProducesResponseType<CreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreatedResponse>> Create(CreateInterviewNoteCommand command, CancellationToken ct)
    {
        var id = await Sender.Send(command, ct);
        Response.Headers.ETag = ETags.Format(0);
        return CreatedAtAction(nameof(GetById), new { id }, new CreatedResponse(id));
    }

    /// <summary>Переоцінити раунд. If-Match: ETag з GET; зайнятий раунд → 409 (unique-індекс).</summary>
    [HttpPut("{id}")]
    [ProducesResponseType<InterviewNoteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<InterviewNoteDto>> Update(string id, UpdateInterviewNoteRequest request,
        [FromHeader(Name = ETags.IfMatchHeader)] string? ifMatch, CancellationToken ct)
    {
        var command = mapper.Map<UpdateInterviewNoteCommand>(request) with
        {
            Id = id, ExpectedVersion = ExpectedVersion(ifMatch)
        };
        var note = await Sender.Send(command, ct);
        SetETag(note.Version);
        return Ok(note);
    }

    /// <summary>Додати коментар у вкладений масив comments.</summary>
    [HttpPost("{id}/comments")]
    [ProducesResponseType<InterviewNoteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<InterviewNoteDto>> AddComment(string id, AddCommentRequest request,
        [FromHeader(Name = ETags.IfMatchHeader)] string? ifMatch, CancellationToken ct)
    {
        var command = mapper.Map<AddInterviewCommentCommand>(request) with
        {
            NoteId = id, ExpectedVersion = ExpectedVersion(ifMatch)
        };
        var note = await Sender.Send(command, ct);
        SetETag(note.Version);
        return Ok(note);
    }

    /// <summary>Видалити нотатку.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(string id, [FromHeader(Name = ETags.IfMatchHeader)] string? ifMatch,
        CancellationToken ct)
    {
        await Sender.Send(new DeleteInterviewNoteCommand(id, ExpectedVersion(ifMatch)), ct);
        return NoContent();
    }
}
