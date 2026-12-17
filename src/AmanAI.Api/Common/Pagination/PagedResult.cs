namespace AmanAI.Api.Common.Pagination;

/// <summary>
/// The one pagination envelope every collection endpoint returns. A bare array cannot
/// carry a total, so clients had no way to know whether they had seen everything.
/// </summary>
public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(Total / (double)PageSize);

    public bool HasNextPage => Page < TotalPages;

    public const int DefaultPageSize = 20;

    /// <summary>
    /// Largest page number accepted. Without a ceiling, <c>(page - 1) * pageSize</c> can
    /// overflow into a negative skip and either throw or silently return the wrong rows.
    /// </summary>
    public const int MaxPage = 1_000_000;

    public static (int Page, int PageSize) Normalize(int page, int pageSize, int maxPageSize = 200)
    {
        var size = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, maxPageSize);
        var index = Math.Clamp(page, 1, MaxPage);
        return (index, size);
    }

    /// <summary>Safe skip for a page/pageSize pair that has already been normalised.</summary>
    public static int Skip(int page, int pageSize) => checked((page - 1) * pageSize);
}
