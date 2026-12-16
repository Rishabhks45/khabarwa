namespace Khabarwa.UI.Services;

/// <summary>
/// Shared client-side table sorting helper for editorial and admin grids.
/// </summary>
public static class TableSortExtensions
{
    public static IEnumerable<T> OrderByWithDirection<T>(
        this IEnumerable<T> source,
        string column,
        bool descending,
        Func<string, T, IComparable?> selector) =>
        descending
            ? source.OrderByDescending(item => selector(column, item))
            : source.OrderBy(item => selector(column, item));
}
