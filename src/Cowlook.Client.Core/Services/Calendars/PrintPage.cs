namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>One sheet of paper: a day, a week or a month, or all days of a list.</summary>
/// <param name="Anchor">For a month a day in it, because its weeks also have days of the neighbours.</param>
public sealed record PrintPage(DateOnly Anchor, IReadOnlyList<DateOnly> Days);
