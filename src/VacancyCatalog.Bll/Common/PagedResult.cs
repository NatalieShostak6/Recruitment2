namespace VacancyCatalog.Bll.Common;

/// <summary>
/// Сторінка колекції. Метадані повертаються в тілі відповіді (а API дублює їх у заголовках
/// X-Total-Count / X-Total-Pages / Link — зручно для кешування й клієнтів, що не читають тіло).
/// </summary>
/// <param name="Items">Елементи поточної сторінки.</param>
/// <param name="TotalCount">Кількість УСІХ записів, що задовольняють фільтр (рахує БД), а не лише на сторінці.</param>
/// <param name="Page">Номер сторінки, з 1.</param>
/// <param name="PageSize">Розмір сторінки після обмеження максимумом.</param>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNext => Page < TotalPages;
    public bool HasPrevious => Page > 1;
}

/// <summary>Спільні параметри пагінації та сортування для ендпоінтів колекцій.</summary>
public abstract class PageQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Номер сторінки, починаючи з 1.</summary>
    public int Page { get; init; } = 1;

    /// <summary>Розмір сторінки (за замовчуванням 20; більші за 100 значення обмежуються до 100).</summary>
    public int PageSize { get; init; } = DefaultPageSize;

    /// <summary>Напрям сортування: asc або desc.</summary>
    public string SortDir { get; init; } = "asc";

    public bool IsDescending => string.Equals(SortDir, "desc", StringComparison.OrdinalIgnoreCase);

    /// <summary>Фактичний розмір сторінки: [1; MaxPageSize].</summary>
    public int EffectivePageSize => Math.Clamp(PageSize, 1, MaxPageSize);

    public int Skip => (Math.Max(Page, 1) - 1) * EffectivePageSize;
}
