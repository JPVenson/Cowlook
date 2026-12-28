using System.Globalization;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Todo;

/// <summary>Makes a rule that is not in the menu.</summary>
public sealed partial class TaskRepeatDialog
{
    private const int LongestSeries = 999;

    private static readonly string[] Units = ["daily", "weekly", "monthly", "yearly"];
    private static readonly string[] Week = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    private readonly HashSet<string> days = [];
    private int interval = 1, count = 10;
    private string unit = "weekly", form = "day", ends = "never";
    private DateOnly? until;
    private ElementReference first;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>The day the task is due. It names the day of the month and of the year.</summary>
    [Parameter] public DateOnly Day { get; set; }
    [Parameter] public Recurrence? Value { get; set; }
    [Parameter] public EventCallback<Recurrence> Confirmed { get; set; }
    [Parameter] public EventCallback Cancelled { get; set; }

    private bool IsValid => interval is >= 1 and <= LongestSeries && (unit != "weekly" || days.Count > 0)
        && ends switch { "until" => until >= Day, "count" => count is >= 1 and <= LongestSeries, _ => true };

    /// <summary>A month can be meant by its date or by its day of the week.</summary>
    private IEnumerable<(string Key, string Label)> Forms
    {
        get
        {
            var weekday = TaskRecurrenceText.DayName(TaskRepetition.NameOf(Day.DayOfWeek), Text);
            var month = Text.Culture.DateTimeFormat.GetMonthName(Day.Month);
            yield return ("day", unit == "monthly" ? Text.Format("Todo.OnDay", Day.Day) : Text.Format("Todo.OnDate", TaskRecurrenceText.DateOf(new("yearlyOnDate", DayOfMonth: Day.Day, Month: Day.Month), Text)));
            foreach (var position in Positions)
            {
                yield return (position, unit == "monthly" ? Text.Format("Todo.OnWeekday", Text[$"Todo.Position.{position}"], weekday)
                    : Text.Format("Todo.OnWeekdayOf", Text[$"Todo.Position.{position}"], weekday, month));
            }
        }
    }

    /// <summary>The fourth Monday can be the last one as well, and only the person knows which is meant.</summary>
    private IEnumerable<string> Positions
    {
        get
        {
            var position = TaskRepetition.PositionOf(Day);
            return position != "last" && Day.AddDays(7).Month != Day.Month ? [position, "last"] : [position];
        }
    }

    protected override void OnInitialized()
    {
        days.Add(TaskRepetition.NameOf(Day.DayOfWeek));
        until = Day.AddMonths(1);
        if (Value is not { Pattern: { } pattern })
        {
            return;
        }

        (interval, unit) = (pattern.Interval, pattern.Type switch { "daily" => "daily", "weekly" => "weekly", "monthlyOnDay" or "monthlyOnWeekday" => "monthly", _ => "yearly" });
        form = pattern.Type is "monthlyOnWeekday" or "yearlyOnWeekday" && pattern.Position is { } position && Positions.Contains(position) ? position : "day";
        if (unit == "weekly" && pattern.DaysOfWeek is { Count: > 0 } chosen)
        {
            days.Clear();
            days.UnionWith(chosen);
        }

        (ends, until, count) = (Value.Until is not null ? "until" : Value.Count is not null ? "count" : "never", Value.Until ?? until, Value.Count ?? count);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await first.FocusAsync();
        }
    }

    private void Toggle(string day)
    {
        if (!days.Remove(day))
        {
            days.Add(day);
        }
    }

    private Recurrence Create()
    {
        string[] weekday = [TaskRepetition.NameOf(Day.DayOfWeek)];
        var pattern = (unit, form) switch
        {
            ("daily", _) => new RecurrencePattern("daily", interval),
            ("weekly", _) => new("weekly", interval, [.. Week.Where(days.Contains)], "monday"),
            ("monthly", "day") => new("monthlyOnDay", interval, DayOfMonth: Day.Day),
            ("monthly", _) => new("monthlyOnWeekday", interval, weekday, Position: form),
            (_, "day") => new("yearlyOnDate", interval, DayOfMonth: Day.Day, Month: Day.Month),
            _ => new("yearlyOnWeekday", interval, weekday, Month: Day.Month, Position: form)
        };
        return new(pattern, ends == "until" ? until : null, ends == "count" ? count : null);
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Cancelled.InvokeAsync() : Task.CompletedTask;
}
