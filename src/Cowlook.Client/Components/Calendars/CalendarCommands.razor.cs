using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>New event, the five views, and what belongs to all of them (specs/ui-05, section 3.2).</summary>
public sealed partial class CalendarCommands
{
    private static readonly (CalendarView View, string Name)[] Views =
        [(CalendarView.Day, "day"), (CalendarView.WorkWeek, "workWeek"), (CalendarView.Week, "week"), (CalendarView.Month, "month"), (CalendarView.Agenda, "agenda")];

    private static readonly int[] DayCounts = [1, 2, 3, 4, 5, 6, 7];
    private static readonly int[] Scales = [60, 30, 15, 10, 6, 5];

    [Inject] private ICalendarService Service { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public CalendarView View { get; set; }
    [Parameter] public EventCallback<CalendarView> ViewChanged { get; set; }

    /// <summary>How many days the day view shows.</summary>
    [Parameter] public int DayCount { get; set; } = 1;
    [Parameter] public EventCallback<int> DayCountChanged { get; set; }
    [Parameter] public EventCallback Created { get; set; }
    [Parameter] public EventCallback Synchronised { get; set; }
    [Parameter] public EventCallback<EventFilter> Filtered { get; set; }
    [Parameter] public EventCallback Printed { get; set; }

    /// <summary>A setting of the calendar was changed here.</summary>
    [Parameter] public EventCallback<CalendarSettingsPatch> Changed { get; set; }

    /// <summary>With one calendar there is nothing to put beside it, and a month has no hours.</summary>
    [Parameter] public bool CanSplit { get; set; }

    private IReadOnlyList<MenuItem> ViewItems =>
        [.. Views.Select(entry => new MenuItem($"calendar.view.{entry.Name}", Text[$"Calendar.View.{entry.Name}"], () => ViewChanged.InvokeAsync(entry.View), IsChecked: entry.View == View))];

    private IReadOnlyList<MenuItem> FilterItems =>
    [
        .. Choices(EventFilter.Kinds, "Kind", Service.Filter.Kind, value => Service.Filter with { Kind = value }),
        .. Choices(EventFilter.ShowsAs, "ShowAs", Service.Filter.ShowAs, value => Service.Filter with { ShowAs = value }),
        .. Choices(EventFilter.Repetitions, "Repetition", Service.Filter.Repetition, value => Service.Filter with { Repetition = value }),
        .. CategoryItems
    ];

    /// <summary>Those of the events that are shown, and the one that is filtered for even if nothing has it now.</summary>
    private IEnumerable<MenuItem> CategoryItems
    {
        get
        {
            string[] names = [.. Service.Items.SelectMany(item => item.Event.Categories).Concat(Service.Filter.Category is { } chosen ? [chosen] : []).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];
            return names.Length == 0 ? [] :
            [
                new("calendar.filter.Category.all", Text["Calendar.Filter.Category.all"], () => Filtered.InvokeAsync(Service.Filter with { Category = null }), IsChecked: Service.Filter.Category is null, StartsGroup: true),
                .. names.Select(name => new MenuItem($"calendar.filter.Category.{name}", name, () => Filtered.InvokeAsync(Service.Filter with { Category = name }),
                    IsChecked: name.Equals(Service.Filter.Category, StringComparison.OrdinalIgnoreCase)))
            ];
        }
    }

    private IEnumerable<MenuItem> Choices(IReadOnlyList<string> values, string name, string current, Func<string, EventFilter> change) =>
        values.Select((value, index) => new MenuItem($"calendar.filter.{name}.{value}", Text[$"Calendar.Filter.{name}.{value}"], () => Filtered.InvokeAsync(change(value)), IsChecked: value == current, StartsGroup: index == 0 && name != "Kind"));

    private IReadOnlyList<MenuItem> OptionItems =>
    [
        new("calendar.sync", Text["Calendar.Synchronise"], () => Synchronised.InvokeAsync(), "refresh"),
        new("calendar.print", $"{Text["Print"]}…", () => Printed.InvokeAsync(), "print"),
        .. DayCounts.Select(count => new MenuItem($"calendar.days.{count}", Text.Say(count == 1 ? "DaysShown.1" : "DaysShown", count),
            () => DayCountChanged.InvokeAsync(count), IsChecked: View == CalendarView.Day && DayCount == count, StartsGroup: count == 1)),
        .. Scales.Select(minutes => new MenuItem($"calendar.scale.{minutes}", Text.Say("Scale", minutes),
            () => Changed.InvokeAsync(new(TimeScaleMinutes: minutes)), IsChecked: Settings.Calendar.SlotMinutes == minutes, StartsGroup: minutes == 60)),
        new("calendar.weekNumbers", Text["Calendar.ShowWeekNumbers"], () => Changed.InvokeAsync(new(ShowWeekNumbers: !Settings.Calendar.ShowWeekNumbers)), IsChecked: Settings.Calendar.ShowWeekNumbers, StartsGroup: true),
        new("calendar.showDeclined", Text["Calendar.ShowDeclined"], () => Changed.InvokeAsync(new(ShowDeclined: !Settings.Calendar.ShowDeclined)), IsChecked: Settings.Calendar.ShowDeclined)
    ];

    private static string NameOf(CalendarView view) => Views.First(entry => entry.View == view).Name;
}
