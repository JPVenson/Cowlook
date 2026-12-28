using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Beside the calendar: a month to jump in, and the calendars to show (specs/ui-05, section 3).</summary>
public sealed partial class CalendarPane
{
    [Inject] private ICalendarService Service { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public DateOnly Date { get; set; }
    [Parameter] public IReadOnlyList<DateOnly> Visible { get; set; } = [];
    [Parameter] public EventCallback<DateOnly> Picked { get; set; }

    /// <summary>Somebody wants another calendar.</summary>
    [Parameter] public EventCallback Added { get; set; }
    [Parameter] public EventCallback<CalendarSummary> Renamed { get; set; }
    [Parameter] public EventCallback<CalendarSummary> Deleted { get; set; }

    private string NameOf(CalendarSummary calendar) =>
        string.Join(", ", new[] { calendar.Name, calendar.Owner, calendar.CanWrite ? null : Text["Calendar.ReadOnly"] }.Where(part => part is not null));

    private List<MenuItem> ItemsOf(CalendarSummary calendar, int index)
    {
        var swatch = Swatch.Match(calendar.Color);
        var items = new List<MenuItem> { new("calendar.calendar.only", Text["Calendar.ShowOnly"], () => Service.ShowOnlyAsync(calendar.Id)) };
        if (calendar is { CanWrite: true, IsDefault: false })
        {
            items.Add(new("calendar.calendar.default", Text["Calendar.MakeDefault"], () => Service.ChangeCalendarAsync(calendar.Id, new(IsDefault: true))));
        }

        items.Add(new("calendar.calendar.reminders", Text["Calendar.ShowReminders"], () => Service.ChangeCalendarAsync(calendar.Id, new(RemindersEnabled: !calendar.RemindersEnabled)), IsChecked: calendar.RemindersEnabled));
        items.Add(new("calendar.calendar.up", Text["Calendar.MoveUp"], () => Service.MoveCalendarAsync(calendar.Id, -1), "low", IsDisabled: index == 0));
        items.Add(new("calendar.calendar.down", Text["Calendar.MoveDown"], () => Service.MoveCalendarAsync(calendar.Id, 1), IsDisabled: index == Service.Calendars.Count - 1));
        items.Add(new("calendar.calendar.rename", Text["Calendar.Rename"], () => Renamed.InvokeAsync(calendar), "compose"));
        if (calendar is { CanManage: true, IsDefault: false })
        {
            items.Add(new("calendar.calendar.delete", Text["Calendar.DeleteCalendar"], () => Deleted.InvokeAsync(calendar), "trash"));
        }

        items.AddRange(Swatch.Keys.Select((key, position) => new MenuItem($"calendar.calendar.color.{key}", Text[$"Calendar.Color.{key}"],
            () => Service.ChangeCalendarAsync(calendar.Id, new(Color: Swatch.ColorOf(key))), IsChecked: key == swatch ? true : null, StartsGroup: position == 0, Colour: Swatch.ColorOf(key))));
        return items;
    }
}
