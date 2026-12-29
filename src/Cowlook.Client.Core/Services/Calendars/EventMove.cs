namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>A new place for an event, whether it was dragged, moved by keys or typed in.</summary>
/// <param name="Start">In the display zone.</param>
/// <param name="End">Exclusive.</param>
/// <param name="IsCopy">The event stays, and another one like it gets the new place.</param>
/// <param name="CalendarId">Another calendar it was dropped into, or null for its own.</param>
public sealed record EventMove(CalendarItem Item, DateTime Start, DateTime End, bool IsCopy = false, Guid? CalendarId = null)
{
    public bool IsNone => HasSameTime && CalendarId is null;

    public bool HasSameTime => Start == Item.Start && End == Item.End;

    /// <summary>The event as it will look.</summary>
    public CalendarItem Moved => Item with { Start = Start, End = End, Event = CalendarId is { } other ? Item.Event with { CalendarId = other } : Item.Event };

    /// <summary>A whole series can get another time of day, but not another day. The form is for that.</summary>
    public bool ChangesDay => Start.Date != Item.Start.Date;
}
