using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal static class UnscopedQuery
{
    /// <summary>Starts the comment that marks such a query in the SQL. The integration tests refuse any other one.</summary>
    public const string Marker = "unscoped:";

    /// <summary>
    /// Lifts the owner filters. Only for the few lookups that have to find out whose data it is.
    /// </summary>
    public static IQueryable<TEntity> Unscoped<TEntity>(this IQueryable<TEntity> query, string reason)
        where TEntity : class => query.IgnoreQueryFilters().TagWith($"{Marker} {reason}");
}
