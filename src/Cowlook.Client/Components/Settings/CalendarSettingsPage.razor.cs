using System.Globalization;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Weeks, working hours and what a new event begins with (specs/ui-04, section 6.3).</summary>
public sealed partial class CalendarSettingsPage
{
    private static readonly int[] Scales = [60, 30, 15, 10, 6, 5];
    private static readonly int[] Durations = [15, 30, 45, 60, 90, 120];
    private static readonly string[] Breaks = ["none", "endEarly", "startLate"];

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Changed { get; set; }

    private CalendarPreferences Calendar => Settings.Calendar;
    private IReadOnlyList<DayOfWeek> Week => CalendarDays.Week(Calendar.FirstDay(Text.Culture));

    private static string Print(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>With the offset of today, as for the zone the times are shown in.</summary>
    private IReadOnlyList<(string Id, string Offset)> Zones { get; set; } = [];

    [Inject] private TimeProvider Clock { get; set; } = default!;

    protected override void OnInitialized() => Zones = ZoneChoices.At(Clock.GetUtcNow());

    /// <summary>Every work day begins with the usual hours, and then each has its own.</summary>
    private Task SetByDayAsync(bool isByDay) => SaveAsync(new(HoursByDay: isByDay ? [.. Calendar.WorkDays.Select(day => ToHours(day, Calendar.WorkStart, Calendar.WorkEnd))] : []));

    /// <summary>Hours that end before they begin are not taken.</summary>
    private Task SaveDayAsync(DayOfWeek day, ChangeEventArgs args, bool isStart)
    {
        var (start, end) = Calendar.HoursOn(day);
        if (!TimeOnly.TryParse(args.Value as string, CultureInfo.InvariantCulture, out var time) || (isStart ? time >= end : time <= start))
        {
            return Task.CompletedTask;
        }

        return SaveAsync(new(HoursByDay: [.. Calendar.HoursByDay.Where(entry => entry.Key != day).Select(entry => ToHours(entry.Key, entry.Value.Start, entry.Value.End)), isStart ? ToHours(day, time, end) : ToHours(day, start, time)]));
    }

    private static DayHours ToHours(DayOfWeek day, TimeOnly start, TimeOnly end) => new(CalendarPreferences.NameOf(day), Print(start), Print(end));

    private static int Number(ChangeEventArgs args) => int.Parse((string)args.Value!, CultureInfo.InvariantCulture);

    /// <summary>One work day is left at least.</summary>
    private Task ToggleAsync(DayOfWeek day)
    {
        DayOfWeek[] days = Calendar.WorkDays.Contains(day) ? [.. Calendar.WorkDays.Where(other => other != day)] : [.. Calendar.WorkDays, day];
        return days.Length == 0 ? Task.CompletedTask : SaveAsync(new(WorkDays: [.. days.Select(CalendarPreferences.NameOf)]));
    }

    /// <summary>Hours that end before they begin are not taken.</summary>
    private Task SaveHoursAsync(ChangeEventArgs args, TimeOnly other, bool isStart) =>
        TimeOnly.TryParse(args.Value as string, CultureInfo.InvariantCulture, out var time) && (isStart ? time < other : time > other)
            ? SaveAsync(new(WorkingHours: isStart ? new(Print(time)) : new(End: Print(time)))) : Task.CompletedTask;

    private async Task SaveAsync(CalendarSettingsPatch patch)
    {
        await Settings.SetCalendarAsync(patch);
        await Changed.InvokeAsync();
    }
}
