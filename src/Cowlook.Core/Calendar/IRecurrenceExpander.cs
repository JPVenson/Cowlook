using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>Turns a rule into starts. A pure function, safe for parallel use.</summary>
public interface IRecurrenceExpander
{
    /// <param name="window">
    /// Starts inside it are returned, its end excluded. Floating times and dates are compared as if they were UTC.
    /// </param>
    ExpansionResult Expand(RecurrenceInput series, Interval window, ExpansionLimits limits);

    /// <summary>The last start of the series.</summary>
    /// <returns>Null if the series has no end or a limit was reached before it.</returns>
    EventTime? FindLast(RecurrenceInput series, ExpansionLimits limits);
}
