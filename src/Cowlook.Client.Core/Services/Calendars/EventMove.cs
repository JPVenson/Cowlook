namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>A new place for an event, whether it was dragged, moved by keys or typed in.</summary>
/// <param name="Start">In the display zone.</param>
/// <param name="End">Exclusive.</param>
/// <param name="IsCopy">The event stays, and another one like it gets the new place.</param>
public sealed record EventMove(CalendarItem Item, DateTime Start, DateTime End, bool IsCopy = false)
{
    public bool IsNone => Start == Item.Start && End == Item.End;

    /// <summary>A whole series can get another time of day, but not another day. The form is for that.</summary>
    public bool ChangesDay => Start.Date != Item.Start.Date;
}
