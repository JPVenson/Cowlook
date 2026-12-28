namespace Cowlook.Core.Calendar;

/// <summary>An edit that the content of the item does not allow. Nothing was changed.</summary>
/// <param name="affectedCount">For <see cref="CalendarEditProblem.ExceptionsAffected"/>, the number of occurrences.</param>
public sealed class CalendarEditException(CalendarEditProblem problem, int affectedCount = 0)
    : Exception($"The calendar item cannot be changed: {problem}.")
{
    public CalendarEditProblem Problem { get; } = problem;

    public int AffectedCount { get; } = affectedCount;
}
