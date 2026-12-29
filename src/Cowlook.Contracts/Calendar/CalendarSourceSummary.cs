namespace Cowlook.Contracts;

/// <summary>Calendars a person has added from somewhere else. <see cref="CalendarSummary.SourceId"/> names them.</summary>
/// <param name="Kind"><c>web</c>: one read-only calendar at an address. <c>server</c>: the calendars of a user at another CalDAV server. <c>holidays</c>, <c>birthdays</c>: made by cowlook.</param>
/// <param name="Host">The part of the address that is no secret.</param>
/// <param name="ReadAt">The last time it worked.</param>
/// <param name="Problem">A constant of <see cref="ProblemCodes"/> if the last attempt failed. What is shown may be old then.</param>
public sealed record CalendarSourceSummary(
    Guid Id, Guid AccountId, string Kind, string Name, string Host, string? UserName = null, DateTimeOffset? ReadAt = null, string? Problem = null);
