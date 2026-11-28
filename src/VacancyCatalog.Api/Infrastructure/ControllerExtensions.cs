using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using VacancyCatalog.Bll.Common;

namespace VacancyCatalog.Api.Infrastructure;

public static class ControllerExtensions
{
    /// <summary>
    /// Явний виклик валідатора FluentValidation. Помилки додаються в ModelState, тож відповідь
    /// <c>ValidationProblem(ModelState)</c> має той самий формат (ValidationProblemDetails з traceId і
    /// correlationId), що й автоматична перевірка DataAnnotations атрибутом [ApiController].
    /// </summary>
    public static async Task<bool> TryValidateAsync<T>(this ControllerBase controller, IValidator<T> validator,
        T instance, CancellationToken cancellationToken)
    {
        var result = await validator.ValidateAsync(instance, cancellationToken);
        foreach (var error in result.Errors)
        {
            controller.ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
        }

        return result.IsValid;
    }

    /// <summary>
    /// Метадані пагінації дублюються в заголовках (окрім тіла): X-Total-Count, X-Total-Pages і Link
    /// (RFC 8288) з посиланнями first/prev/next/last, що зберігають усі інші параметри запиту.
    /// </summary>
    public static void AddPaginationHeaders<T>(this HttpResponse response, PagedResult<T> page)
    {
        response.Headers["X-Total-Count"] = page.TotalCount.ToString();
        response.Headers["X-Total-Pages"] = page.TotalPages.ToString();

        var request = response.HttpContext.Request;
        var links = new List<string> { Link(request, 1, "first") };
        if (page.HasPrevious)
        {
            links.Add(Link(request, page.Page - 1, "prev"));
        }

        if (page.HasNext)
        {
            links.Add(Link(request, page.Page + 1, "next"));
        }

        links.Add(Link(request, Math.Max(page.TotalPages, 1), "last"));
        response.Headers.Link = string.Join(", ", links);
    }

    private static string Link(HttpRequest request, int page, string rel)
    {
        var query = request.Query
            .Where(q => !q.Key.Equals("page", StringComparison.OrdinalIgnoreCase))
            .SelectMany(q => q.Value.Select(v => new KeyValuePair<string, string?>(q.Key, v)))
            .Append(new KeyValuePair<string, string?>("page", page.ToString()));

        var url = QueryHelpers.AddQueryString($"{request.PathBase}{request.Path}", query);
        return $"<{url}>; rel=\"{rel}\"";
    }
}
