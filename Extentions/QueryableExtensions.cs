using System.Linq.Dynamic.Core;

namespace e_commerce.Extentions;

public static class QueryableExtensions
{
    /// <summary>
    /// Sorts by a client supplied column only when that column is on the allowed
    /// list, so a query string can never inject an arbitrary dynamic LINQ expression.
    /// </summary>
    public static IQueryable<T> ApplySort<T>(
        this IQueryable<T> source,
        RequestFilters filters,
        IReadOnlyCollection<string> allowedColumns)
    {
        if (string.IsNullOrWhiteSpace(filters.SortColumn))
            return source;

        var column = allowedColumns.FirstOrDefault(
            allowed => string.Equals(allowed, filters.SortColumn, StringComparison.OrdinalIgnoreCase));

        if (column is null)
            return source;

        var direction = string.Equals(filters.SortDirection, "desc", StringComparison.OrdinalIgnoreCase)
            ? "desc"
            : "asc";

        return source.OrderBy($"{column} {direction}");
    }
}
