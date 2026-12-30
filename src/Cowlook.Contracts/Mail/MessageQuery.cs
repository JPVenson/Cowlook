using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Asks for a part of a list (architecture/05, section 3.7).</summary>
/// <param name="CollapseThreads">One row for each conversation.</param>
/// <param name="GroupBy"><c>none</c>, <c>date</c> for the order by time, or <c>value</c> for the orders by sender, size and importance.</param>
/// <param name="Zone">Time zone of the person, for "today" and "yesterday".</param>
/// <param name="AnchorId">Start the part at this row instead of a position.</param>
/// <param name="AnchorOffset">Rows between the anchor and the start. Negative means before it.</param>
public sealed record MessageQuery(
    [Required] MessageScope Scope,
    MessageFilter? Filter = null,
    MessageSort? Sort = null,
    bool CollapseThreads = false,
    [AllowedValues("none", "date", "value")] string GroupBy = "none",
    [StringLength(64)] string? Zone = null,
    [AllowedValues("monday", "sunday", "saturday")] string FirstDayOfWeek = "monday",
    [Range(0, int.MaxValue)] int Position = 0,
    Guid? AnchorId = null,
    [Range(-500, 500)] int AnchorOffset = 0,
    [Range(1, 200)] int Limit = 100);
