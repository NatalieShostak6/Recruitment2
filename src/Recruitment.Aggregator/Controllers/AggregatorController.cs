using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Recruitment.Aggregator.Aggregation;

namespace Recruitment.Aggregator.Controllers;

/// <summary>
/// Композитні запити: одна відповідь замість кількох окремих звернень клієнта до різних сервісів.
/// Лаб. 06: повна відповідь кешується в Redis на 30 с (заголовок <c>X-Cache</c>); <c>Cache-Control: no-cache</c> —
/// зібрати заново. У Development заголовок <c>X-Aggregator-Transport: http|grpc</c> вибирає транспорт до сервісів.
/// </summary>
[ApiController]
[Route("api/aggregator")]
[Produces("application/json")]
public sealed class AggregatorController(CachedRecruitmentAggregator aggregator) : ControllerBase
{
    /// <summary>Клієнт просить свіжі дані: <c>Cache-Control: no-cache</c> (або <c>no-store</c>).</summary>
    private bool BypassCache =>
        Request.GetTypedHeaders().CacheControl is { } cacheControl && (cacheControl.NoCache || cacheControl.NoStore);

    /// <summary>
    /// Повна картка заявки: заявка й історія (recruitment-api), кандидат + резюме, актуальна вакансія
    /// (vacancy-catalog-api), співбесіди (talent-profiles-api) і збіг навичок. Якщо якийсь сервіс, крім
    /// recruitment-api, недоступний — 200 з частковими даними й поясненням у <c>warnings</c>.
    /// </summary>
    /// <response code="200">Картка (можливо, часткова — див. warnings і sources).</response>
    /// <response code="404">Заявки не існує.</response>
    /// <response code="503">recruitment-api недоступний — без заявки картку не побудувати.</response>
    [HttpGet("applications/{id:long}/full")]
    [ProducesResponseType<ApplicationCardDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ApplicationCardDto>> GetApplicationCard([Range(1, long.MaxValue)] long id,
        CancellationToken cancellationToken)
    {
        try
        {
            var card = await aggregator.GetApplicationCardAsync(id, BypassCache, cancellationToken);
            return card is null
                ? Problem(statusCode: StatusCodes.Status404NotFound, title: "Application not found",
                    detail: $"Application {id} does not exist.")
                : Ok(card);
        }
        catch (UpstreamUnavailableException exception)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Required service is unavailable", detail: exception.Message);
        }
    }

    /// <summary>
    /// Воронка вакансії: вакансія (vacancy-catalog-api), заявки на неї (recruitment-api) і підсумки співбесід
    /// (talent-profiles-api) — усі три сервіси опитуються паралельно; будь-який з них може бути недоступний.
    /// </summary>
    /// <response code="200">Воронка (можливо, часткова — див. warnings і sources).</response>
    /// <response code="404">Вакансії немає ні в каталозі, ні в заявках.</response>
    /// <response code="503">Жоден сервіс не відповів.</response>
    [HttpGet("vacancies/{id:long}/pipeline")]
    [ProducesResponseType<VacancyPipelineDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<VacancyPipelineDto>> GetVacancyPipeline([Range(1, long.MaxValue)] long id,
        CancellationToken cancellationToken)
    {
        try
        {
            var pipeline = await aggregator.GetVacancyPipelineAsync(id, BypassCache, cancellationToken);
            return pipeline is null
                ? Problem(statusCode: StatusCodes.Status404NotFound, title: "Vacancy not found",
                    detail: $"Vacancy {id} does not exist.")
                : Ok(pipeline);
        }
        catch (UpstreamUnavailableException exception)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Services are unavailable", detail: exception.Message);
        }
    }
}
