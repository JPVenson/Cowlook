using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>What there is to know about an event at a glance, and what can be done with it (specs/ui-05, section 7.6).</summary>
public sealed partial class EventPeek
{
    private static readonly string[] Answers = ["accepted", "tentative", "declined"];

    private string? loaded;

    [Inject] private ICalendarService Service { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public CalendarItem Item { get; set; } = default!;
    [Parameter, EditorRequired] public string Anchor { get; set; } = "";
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>With the scope, or null if it still has to be asked.</summary>
    [Parameter] public EventCallback<string?> Edited { get; set; }
    [Parameter] public EventCallback<string?> Deleted { get; set; }
    [Parameter] public EventCallback Opened { get; set; }
    [Parameter] public EventCallback TimeRequested { get; set; }
    [Parameter] public EventCallback<string> Answered { get; set; }

    /// <summary>Somebody wants to ask the organiser for another time.</summary>
    [Parameter] public EventCallback Proposed { get; set; }

    /// <summary>Somebody wants to send the event to others who are not in it.</summary>
    [Parameter] public EventCallback Forwarded { get; set; }
    [Parameter] public EventCallback<KeyboardEventArgs> KeyPressed { get; set; }

    private EventDetail? Detail { get; set; }
    private bool HasError { get; set; }
    private EventSummary Event => Item.Event;
    private CalendarSummary? Calendar => Service.FindCalendar(Event.CalendarId);
    private string Color => Calendar?.Color ?? "#69797e";
    private DateOnly SeriesStart => Detail?.SeriesStart is { } start ? start.Date ?? (start.Local is { } local ? DateOnly.FromDateTime(CalendarItem.Parse(local)) : Item.FirstDay) : Item.FirstDay;
    private bool CanRemove => Calendar?.CanWrite == true && Event is { HasAttendees: true, IsOrganizer: false };
    private string DeleteLabel => Text[Event is { HasAttendees: true, IsOrganizer: true } ? "Calendar.CancelMeeting" : "Calendar.Delete"];

    /// <summary>The time where the event belongs, if that is another zone.</summary>
    private string? OwnZone => Event.Start is { Kind: "zoned", Local: { } local, Zone: { } zone } && CalendarItem.Parse(local) != Item.Start
        ? $"{Text.Time(CalendarItem.Parse(local))} {zone}" : null;

    private string People => Event is { IsOrganizer: false, Organizer: { } organizer }
        ? Text.Say("InvitedBy", organizer.Name ?? organizer.Address)
        : Detail is null ? Text["Calendar.Attendees"]
        : string.Join(", ", Detail.Attendees.GroupBy(attendee => Text.Response(attendee.Response)).Select(group => $"{group.Count()} {group.Key}"));

    private IEnumerable<string> Properties
    {
        get
        {
            yield return Text.ShowAs(Event.ShowAs);
            if (Event.Classification != "normal")
            {
                yield return Text["Calendar.Private"];
            }

            if (Event.MyResponse is { } response)
            {
                yield return Text.Response(response);
            }

            foreach (var reminder in Detail?.Reminders.Where(reminder => reminder is { MinutesBefore: not null, FromEnd: false }) ?? [])
            {
                yield return Text.Reminder(reminder.MinutesBefore, Event.IsAllDay);
            }
        }
    }

    private IReadOnlyList<MenuItem> EditItems => [.. EventDialogs.ScopesOf(Event).Select(scope =>
        new MenuItem($"calendar.event.edit.{scope}", Text[$"Calendar.Scope.{scope}"], () => Edited.InvokeAsync(scope)))];

    private IReadOnlyList<MenuItem> DeleteItems => [.. EventDialogs.ScopesOf(Event).Select(scope =>
        new MenuItem($"calendar.event.delete.{scope}", Text[$"Calendar.Scope.{scope}"], () => Deleted.InvokeAsync(scope)))];

    /// <summary>The card stays open while others change the event: somebody answers, or the organiser moves it.</summary>
    protected override Task OnParametersSetAsync() => Event.Etag == loaded ? Task.CompletedTask : LoadAsync();

    /// <summary>Only addresses of the web become links, whatever somebody has written there.</summary>
    private static string? Address(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var address) && address.Scheme is ("http" or "https") ? address.AbsoluteUri : null;

    private async Task LoadAsync()
    {
        HasError = false;
        loaded = Event.Etag;
        Detail = await Service.GetAsync(Event.EventId, Event.OccurrenceKey);
        HasError = Detail is null;
    }
}
