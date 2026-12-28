namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Where a card stands in the column of a day.</summary>
/// <param name="Start">Minute of the day by wall clock.</param>
/// <param name="Column">Counted from zero among <paramref name="ColumnCount"/> columns of the same width.</param>
/// <param name="Span">How many of them the card covers.</param>
public sealed record PlacedEvent(CalendarItem Item, int Start, int End, int Column, int Span, int ColumnCount);
