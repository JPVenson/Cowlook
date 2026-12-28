namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Where a bar or a chip lies in a row of days.</summary>
/// <param name="FirstDay">Index of the first day it covers in this row.</param>
/// <param name="IsCutBefore">The event has begun before this row.</param>
/// <param name="IsCutAfter">It goes on after this row.</param>
public sealed record PlacedBar(CalendarItem Item, int FirstDay, int DayCount, int Lane, bool IsCutBefore, bool IsCutAfter);
