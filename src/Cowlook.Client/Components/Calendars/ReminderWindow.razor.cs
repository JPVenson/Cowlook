using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Mail;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Calendars;

/// <summary>
/// What is due, in every part of the application (specs/ui-05, section 12). It never takes the focus, and closing it puts nothing
/// away: a small button brings it back.
/// </summary>
public sealed partial class ReminderWindow : IDisposable
{
    /// <summary>After a holiday there can be hundreds. "Dismiss all" is for those.</summary>
    private const int MaxRows = 20;
    private static readonly int[] SnoozeMinutes = [5, 10, 15, 30, 60, 120, 1440];

    private string announcement = "";

    [Inject] private IReminderService Reminders { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    private bool IsOpen { get; set; }

    public void Dispose()
    {
        Reminders.Changed -= Refresh;
        Reminders.Arrived -= Show;
    }

    protected override Task OnInitializedAsync()
    {
        Reminders.Changed += Refresh;
        Reminders.Arrived += Show;
        return Reminders.LoadAsync();
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private void Show() => _ = InvokeAsync(() =>
    {
        IsOpen = true;
        if (Settings.NoticeSound)
        {
            _ = PlayAsync();
        }

        announcement = Reminders.Due is [.., var latest] ? $"{Text["Calendar.Reminder"]}: {latest.Title}, {When(latest)}" : "";
        StateHasChanged();
    });

    private async Task PlayAsync()
    {
        await using var sound = new ScriptModule(Script, MailNotices.ScriptPath);
        await sound.RunAsync("play");
    }

    private string When(DueReminder item)
    {
        if (item.DisplayStart is not { } text)
        {
            return "";
        }

        var start = CalendarItem.Parse(text);
        var now = Clock.GetLocalNow().DateTime;
        var day = DateOnly.FromDateTime(start);
        var name = start.Date == now.Date ? Text["Calendar.Today"] : start.Date == now.Date.AddDays(1) ? Text["Calendar.Tomorrow"] : Text.Date(day, "weekdayDay");
        return item.IsAllDay ? name : $"{name}, {Text.Time(start)} · {Text.Distance(start, now)}";
    }

    private IReadOnlyList<MenuItem> SnoozeItems(DueReminder item) => [.. SnoozeMinutes.Select(minutes =>
        new MenuItem($"reminders.snooze.{minutes}", Text.Say("In", Text.Length(minutes)), () => Reminders.SnoozeAsync([item.Id], minutes)))];

    private void Open(DueReminder item)
    {
        IsOpen = false;
        Navigation.NavigateTo(item.Kind == "task" ? $"tasks?task={item.ItemId}" : CalendarAddress.Of(item.ItemId, item.OccurrenceKey));
    }
}
