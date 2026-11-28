namespace TalentProfiles.Application.Common.Models;

/// <summary>
/// Сторінка за номером (skip/limit). <see cref="TotalCount"/> — кількість документів у MongoDB, що відповідають
/// фільтру (рахує той самий aggregation pipeline через $facet), а не довжина сторінки.
/// </summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, long TotalCount)
{
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling(TotalCount / (double)PageSize) : 0;
    public bool HasNextPage => Page < TotalPages;
}

/// <summary>
/// Курсорна сторінка: наступна починається ПІСЛЯ останнього отриманого документа (<c>_id &lt; cursor</c>),
/// тож вартість не росте з номером сторінки, як у skip. <see cref="NextCursor"/> = null — даних більше немає.
/// </summary>
public sealed record CursorPage<T>(IReadOnlyList<T> Items, int Limit, string? NextCursor)
{
    public bool HasMore => NextCursor is not null;
}
