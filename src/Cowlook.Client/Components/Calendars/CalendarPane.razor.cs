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
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public DateOnly Date { get; set; }
    [Parameter] public IReadOnlyList<DateOnly> Visible { get; set; } = [];
    [Parameter] public EventCallback<DateOnly> Picked { get; set; }

    /// <summary>Somebody wants another calendar.</summary>
    [Parameter] public EventCallback Added { get; set; }
    [Parameter] public EventCallback<CalendarSummary> Renamed { get; set; }
    [Parameter] public EventCallback<CalendarSummary> Deleted { get; set; }
    [Parameter] public EventCallback<CalendarSummary> Shared { get; set; }

    /// <summary>Others are to read a calendar without signing in.</summary>
    [Parameter] public EventCallback<CalendarSummary> Published { get; set; }

    /// <summary>A source needs another address or password.</summary>
    [Parameter] public EventCallback<CalendarSourceSummary> SourceChanged { get; set; }
    [Parameter] public EventCallback<CalendarSourceSummary> SourceRemoved { get; set; }

    private CalendarSummary? colouring;

    /// <summary>Says which mailbox it is about, unless there is only one.</summary>
    private string? Failure => Service.Accounts.Where(account => account.State == "failed").ToArray() switch
    {
        [] => null,
        var failed when Service.Accounts.Count == 1 => Text["Calendar.NotConnected"],
        var failed => $"{Text["Calendar.NotConnected"]} ({string.Join(", ", failed.Select(account => Accounts.Find(account.AccountId)?.Address).OfType<string>())})"
    };

    private CalendarSourceSummary? SourceOf(CalendarSummary calendar) => calendar.SourceId is { } id ? Service.Sources.FirstOrDefault(source => source.Id == id) : null;

    /// <summary>Two servers can have calendars of the same name. One from the web already has the name the person gave it.</summary>
    private static string? HostOf(CalendarSourceSummary? source) => source is { Kind: "server" } ? source.Host : null;

    private string NameOf(CalendarSummary calendar) =>
        string.Join(", ", new[] { Accounts.NameIn(calendar.AccountId, calendar.Name), calendar.Owner ?? HostOf(SourceOf(calendar)), calendar.CanWrite ? null : Text["Calendar.ReadOnly"] }.Where(part => part is not null));

    private List<MenuItem> ItemsOf(CalendarSummary calendar)
    {
        var swatch = Swatch.Match(calendar.Color);
        var neighbours = Service.Calendars.Where(other => other.AccountId == calendar.AccountId).Select(other => other.Id).ToList();
        var index = neighbours.IndexOf(calendar.Id);
        var items = new List<MenuItem> { new("calendar.calendar.only", Text["Calendar.ShowOnly"], () => Service.ShowOnlyAsync(calendar.Id)) };
        if (calendar is { CanWrite: true, IsDefault: false })
        {
            items.Add(new("calendar.calendar.default", Text["Calendar.MakeDefault"], () => Service.ChangeCalendarAsync(calendar.Id, new(IsDefault: true))));
        }

        items.Add(new("calendar.calendar.reminders", Text["Calendar.ItsReminders"], () => Service.ChangeCalendarAsync(calendar.Id, new(RemindersEnabled: !calendar.RemindersEnabled)), IsChecked: calendar.RemindersEnabled));
        if (calendar.MakesBusy is { } makesBusy)
        {
            items.Add(new("calendar.calendar.busy", Text["Calendar.MakesBusy"], () => Service.ChangeCalendarAsync(calendar.Id, new(MakesBusy: !makesBusy)), IsChecked: makesBusy));
        }

        items.Add(new("calendar.calendar.up", Text["Calendar.MoveUp"], () => Service.MoveCalendarAsync(calendar.Id, -1), IsDisabled: index == 0));
        items.Add(new("calendar.calendar.down", Text["Calendar.MoveDown"], () => Service.MoveCalendarAsync(calendar.Id, 1), IsDisabled: index == neighbours.Count - 1));
        items.Add(new("calendar.calendar.rename", Text["Calendar.Rename"], () => Renamed.InvokeAsync(calendar), "compose"));
        if (calendar.CanShare)
        {
            items.Add(new("calendar.calendar.share", Text["Share.menu"], () => Shared.InvokeAsync(calendar), "people"));
        }

        if (calendar.CanPublish)
        {
            items.Add(new("calendar.calendar.publish", Text["Calendar.Publish.menu"], () => Published.InvokeAsync(calendar), "link", IsChecked: calendar.IsPublished ? true : null));
        }

        items.Add(MenuItem.ForFile("calendar.calendar.export", Text["Calendar.Export"], Service.GetExportAddress(calendar.Id)));
        if (calendar.CanLeave)
        {
            items.Add(new("calendar.calendar.leave", Text["Share.leave"], () => Deleted.InvokeAsync(calendar), "trash"));
        }
        else if (calendar is { CanManage: true, IsDefault: false })
        {
            items.Add(new("calendar.calendar.delete", Text["Calendar.DeleteCalendar"], () => Deleted.InvokeAsync(calendar), "trash"));
        }

        if (SourceOf(calendar) is { } source)
        {
            items.AddRange(ItemsOf(source));
        }

        items.AddRange(Swatch.Keys.Select((key, position) => new MenuItem($"calendar.calendar.color.{key}", Text[$"Calendar.Color.{key}"],
            () => Service.ChangeCalendarAsync(calendar.Id, new(Color: Swatch.ColorOf(key))), IsChecked: key == swatch ? true : null, StartsGroup: position == 0, Colour: Swatch.ColorOf(key))));
        items.Add(new("calendar.calendar.color.other", Text["Calendar.Color.other"], () => ChooseColour(calendar), IsChecked: swatch is null ? true : null, Colour: swatch is null ? calendar.Color : null));
        return items;
    }

    private Task ChooseColour(CalendarSummary? calendar)
    {
        colouring = calendar;
        StateHasChanged();
        return Task.CompletedTask;
    }

    private async Task TakeColourAsync(Guid calendarId, string colour)
    {
        colouring = null;
        await Service.ChangeCalendarAsync(calendarId, new(Color: colour));
    }

    private List<MenuItem> ItemsOf(CalendarSourceSummary source) =>
    [
        .. source.Kind is "holidays" or "birthdays" ? Array.Empty<MenuItem>() : [new("calendar.source.change", Text[source.Kind == "web" ? "Calendar.Source.changeAddress" : "Calendar.Source.changePassword"], () => SourceChanged.InvokeAsync(source), "lock")],
        new("calendar.source.remove", Text[source.Kind == "server" ? "Calendar.Source.removeServer" : "Calendar.Source.remove"], () => SourceRemoved.InvokeAsync(source), "trash")
    ];
}
