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
    private static readonly int[] Scales = [60, 30, 15];

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Changed { get; set; }

    private CalendarPreferences Calendar => Settings.Calendar;
    private IReadOnlyList<DayOfWeek> Week => CalendarDays.Week(Calendar.FirstDay(Text.Culture));

    private static string Print(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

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
