using System.Globalization;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>How often an event repeats. Everything it offers has the start date as its first occurrence (specs/ui-05, section 8.4).</summary>
public sealed partial class RecurrenceEditor
{
    private static readonly string[] Types = ["daily", "weekly", "monthlyOnDay", "monthlyOnWeekday", "yearlyOnDate", "yearlyOnWeekday"];

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public Recurrence? Value { get; set; }
    [Parameter] public EventCallback<Recurrence?> ValueChanged { get; set; }
    [Parameter, EditorRequired] public DateOnly Start { get; set; }
    [Parameter] public DayOfWeek FirstDay { get; set; }

    private string Type => Value is null ? "" : Value.Pattern?.Type ?? "custom";
    private string EndKind => Value switch { { Until: not null } => "until", { Count: not null } => "count", _ => "never" };

    private static string Unit(string type) => type switch { "daily" => "day", "weekly" => "week", "monthlyOnDay" or "monthlyOnWeekday" => "month", _ => "year" };

    private static int Number(ChangeEventArgs args, int before) =>
        int.TryParse(args.Value as string, CultureInfo.InvariantCulture, out var number) ? Math.Clamp(number, 1, 999) : before;

    private Task Choose(string? type) => type switch
    {
        "custom" => Task.CompletedTask,
        null or "" => ValueChanged.InvokeAsync(null),
        _ => ValueChanged.InvokeAsync(new(RecurrencePatterns.For(type, Start, Value?.Pattern?.Interval ?? 1, FirstDay), Value?.Until, Value?.Count))
    };

    private Task Change(RecurrencePattern pattern) => ValueChanged.InvokeAsync(Value! with { Pattern = pattern });

    private Task Toggle(RecurrencePattern pattern, string day)
    {
        string[] days = pattern.DaysOfWeek?.Contains(day) == true ? [.. pattern.DaysOfWeek.Where(other => other != day)] : [.. pattern.DaysOfWeek ?? [], day];
        return Change(RecurrencePatterns.For("weekly", Start, pattern.Interval, FirstDay, days));
    }

    private Task ChooseEnd(string? kind) => ValueChanged.InvokeAsync(kind switch
    {
        "until" => Value! with { Until = Value.Until ?? Start.AddMonths(3), Count = null },
        "count" => Value! with { Until = null, Count = Value.Count ?? 10 },
        _ => Value! with { Until = null, Count = null }
    });

    private Task TakeUntil(ChangeEventArgs args) => DateOnly.TryParseExact(args.Value as string, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
        ? ValueChanged.InvokeAsync(Value! with { Until = date < Start ? Start : date }) : Task.CompletedTask;
}
