using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using VacancyCatalog.Api.Infrastructure;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;

namespace VacancyCatalog.Api.Controllers;

/// <summary>Компанії-роботодавці з профілем (1:1), відділами (1:N) і вакансіями (1:N).</summary>
[ApiController]
[Route("api/companies")]
public sealed class CompaniesController(ICompanyService service) : ControllerBase
{
    /// <summary>Список компаній з пагінацією, пошуком і сортуванням (друга специфікація, проєкція в SQL).</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<CompanyListItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<CompanyListItemDto>>> GetList([FromQuery] CompanyQuery query,
        [FromServices] IValidator<CompanyQuery> validator, CancellationToken cancellationToken)
    {
        if (!await this.TryValidateAsync(validator, query, cancellationToken))
        {
            return ValidationProblem(ModelState);
        }

        var page = await service.GetListAsync(query, cancellationToken);
        Response.AddPaginationHeaders(page);
        return Ok(page);
    }

    /// <summary>Компанія (explicit loading): вакансії довантажуються окремим запитом лише з includeVacancies=true.</summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType<CompanyDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CompanyDetailsDto>> GetById(long id, [FromQuery] bool includeVacancies,
        CancellationToken cancellationToken) =>
        Ok(await service.GetByIdAsync(id, includeVacancies, cancellationToken));

    /// <summary>Створює компанію разом із профілем і відділами (одна транзакція).</summary>
    /// <response code="409">Компанія з таким slug уже існує.</response>
    [HttpPost]
    [ProducesResponseType<CompanyDetailsDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CompanyDetailsDto>> Create(CreateCompanyDto input,
        [FromServices] IValidator<CreateCompanyDto> validator, CancellationToken cancellationToken)
    {
        if (!await this.TryValidateAsync(validator, input, cancellationToken))
        {
            return ValidationProblem(ModelState);
        }

        var created = await service.CreateAsync(input, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>М'яко видаляє компанію разом із відділами й закритими вакансіями.</summary>
    /// <response code="409">У компанії є відкриті вакансії.</response>
    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await service.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
