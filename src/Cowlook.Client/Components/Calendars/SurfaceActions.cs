using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>What somebody can do on a surface of the calendar. The page decides what follows.</summary>
/// <param name="Peek">A click or Space on an event.</param>
/// <param name="Open">A double click or Enter.</param>
/// <param name="Menu">A right click, a long press or Shift+F10.</param>
/// <param name="Key">Any other key on an event.</param>
/// <param name="OpenDay">A click on the number of a day.</param>
/// <param name="More">A click on "+N": show everything of that day, or everything of one calendar if it has hours of its own.</param>
public sealed record SurfaceActions(
    EventCallback<EventBlock> Peek, EventCallback<EventBlock> Open, EventCallback<(EventBlock Block, MouseEventArgs Args)> Menu,
    EventCallback<(EventBlock Block, KeyboardEventArgs Args)> Key, EventCallback<DateOnly> OpenDay, EventCallback<(DateOnly Day, Guid? CalendarId)> More);
