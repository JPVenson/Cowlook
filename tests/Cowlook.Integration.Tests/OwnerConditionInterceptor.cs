using System.Data.Common;
using System.Text.RegularExpressions;
using Cowlook.Persistence.Repositories;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Cowlook.Integration.Tests;

/// <summary>
/// Fails every statement of the whole suite that touches an owned table without saying whose rows it means
/// (architecture/06, section 10, statement test).
/// </summary>
internal sealed partial class OwnerConditionInterceptor : DbCommandInterceptor
{
    /// <returns>The table without an owner, or null if the statements are fine.</returns>
    public static string? FindViolation(string sql) => sql.Split(";\n").Select(FindInStatement).FirstOrDefault(table => table is not null);

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) => Check(command, result);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) => new(Check(command, result));

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result) => Check(command, result);

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default) => new(Check(command, result));

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result) => Check(command, result);

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<object> result, CancellationToken cancellationToken = default) => new(Check(command, result));

    private static T Check<T>(DbCommand command, T result) => FindViolation(command.CommandText) is { } table
        ? throw new InvalidOperationException($"No owner condition for {table} in: {command.CommandText}")
        : result;

    private static string? FindInStatement(string statement)
    {
        if (statement.Contains($"-- {UnscopedQuery.Marker}", StringComparison.Ordinal))
        {
            return null;
        }

        var sql = Comment().Replace(statement, "").Trim();
        if (!DataStatement().IsMatch(sql))
        {
            return null;
        }

        foreach (Match table in Table().Matches(sql))
        {
            if (table.Groups["name"].Value == "pending_authorization")
            {
                // Somebody who is signing in is nobody yet.
                return null;
            }

            // The principal is its own owner. Every other table names one of the two.
            var owner = table.Groups["name"].Value == "principal" ? "id" : "(principal_id|account_id)";
            var alias = table.Groups["alias"].Value;
            var column = alias.Length == 0 ? $@"\b{owner}\b" : $@"\b{alias}\.{owner}\b";
            var condition = table.Groups["verb"].Value == "INTO"
                ? $@"INTO\s+\S+\s*\([^)]*\b{owner}\b"
                : $@"({column}\s*=)|(=\s*{column})";
            if (!Regex.IsMatch(sql, condition))
            {
                return table.Groups["name"].Value;
            }
        }

        // Tables that are only joined to each other still belong to everybody. Somewhere a value has to come in.
        return Table().IsMatch(sql) && !sql.StartsWith("INSERT", StringComparison.Ordinal) && !OwnerParameter().IsMatch(sql)
            ? "any table"
            : null;
    }

    [GeneratedRegex(@"^--.*$", RegexOptions.Multiline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"^(SELECT|INSERT|UPDATE|DELETE|WITH)\b")]
    private static partial Regex DataStatement();

    [GeneratedRegex(@"\b(?<verb>FROM|JOIN|UPDATE|INTO)\s+(core|auth|cache)\.(?<name>\w+)(\s+AS\s+(?<alias>\w+))?")]
    private static partial Regex Table();

    [GeneratedRegex(@"\b(principal_id|account_id|id)\s*=\s*(ANY\s*\()?@")]
    private static partial Regex OwnerParameter();
}
