using Cowlook.Client.Core.Services;
using System.Globalization;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <summary>What the calendar says about events, days and times, in the language of the person.</summary>
internal static class CalendarText
{
    /// <summary>The choices for an event with a time, in minutes before it.</summary>
    public static readonly int[] TimedReminders = [0, 5, 10, 15, 30, 60, 120, 720, 1440, 10_080];

    /// <summary>The choices for whole days, counted from midnight: on the day at 9:00, and 1, 2 and 7 days before at 9:00.</summary>
    public static readonly int[] DayReminders = [-540, 900, 2340, 9540];

    public static string Say(this MailText text, string key, params object?[] values) => text.Format($"Calendar.{key}", values);

    public static RecurrenceText Recurrences(this MailText text) => new(key => text[$"Calendar.{key}"], text.Culture);

    public static string Time(this MailText text, DateTime time) => time.ToString("t", text.Culture);

    public static string Date(this MailText text, DateOnly day, string format) => day.ToString(text[$"Calendar.Format.{format}"], text.Culture);

    /// <summary>What is on the screen, for example "14 – 20 December 2026".</summary>
    public static string RangeTitle(this MailText text, CalendarView view, DateOnly anchor, IReadOnlyList<DateOnly> days)
    {
        if (view == CalendarView.Month)
        {
            return text.Date(anchor, "month");
        }

        var (first, last) = (days[0], days[^1]);
        return days.Count == 1 ? text.Date(first, "long")
            : (first.Year, first.Month) == (last.Year, last.Month) ? $"{text.Date(first, "dayOnly")} – {text.Date(last, "date")}"
            : $"{text.Date(first, first.Year == last.Year ? "dayMonth" : "date")} – {text.Date(last, "date")}";
    }

    /// <summary>Date and time of an event in one line.</summary>
    public static string When(this MailText text, CalendarItem item) => text.When(item.Start, item.End, item.Event.IsAllDay);

    /// <param name="end">Exclusive.</param>
    public static string When(this MailText text, DateTime start, DateTime end, bool isAllDay)
    {
        var (first, last) = (DateOnly.FromDateTime(start), DateOnly.FromDateTime(end));
        if (isAllDay)
        {
            last = end > start ? last.AddDays(-1) : last;
            return first == last ? $"{text.Date(first, "long")}, {text["Calendar.AllDayWord"]}" : $"{text.Date(first, "long")} – {text.Date(last, "long")}";
        }

        return first == last || (end == start.Date.AddDays(1))
            ? $"{text.Date(first, "long")}, {text.Hours(start, end)}"
            : $"{text.Date(first, "long")}, {text.Time(start)} – {text.Date(last, "long")}, {text.Time(end)}";
    }

    public static string Hours(this MailText text, DateTime start, DateTime end) => start == end ? text.Time(start) : $"{text.Time(start)} – {text.Time(end)}";

    public static string TitleOf(this MailText text, EventSummary summary)
    {
        var title = summary.Title.Trim().Length == 0 ? text["Calendar.NoTitle"] : summary.Title;
        return summary.Status == "cancelled" ? text.Say("CancelledTitle", title) : title;
    }

    public static string ShowAs(this MailText text, string value) =>
        text[$"Calendar.ShowAs.{(value is "free" or "tentative" or "outOfOffice" or "workingElsewhere" ? value : "busy")}"];

    public static string Response(this MailText text, string value) =>
        text[$"Calendar.Response.{(value is "accepted" or "tentative" or "declined" or "delegated" ? value : "needsAction")}"];

    /// <summary>Everything somebody hears about an event, in a fixed order (specs/ui-05, section 16.5).</summary>
    public static string NameOf(this MailText text, CalendarItem item, CalendarSummary? calendar)
    {
        var summary = item.Event;
        string?[] parts =
        [
            text.TitleOf(summary),
            text.When(item),
            summary.Location,
            calendar is null ? null : text.Say("InCalendar", calendar.Name),
            text.ShowAs(summary.ShowAs),
            summary.Kind == "exception" ? text["Calendar.ChangedOccurrence"] : summary.IsRecurring ? text["Calendar.Repeats"] : null,
            summary.Classification == "normal" ? null : text["Calendar.Private"],
            summary.MyResponse is { } response ? text.Response(response) : null,
            summary is { HasAttendees: true, Organizer: { } organizer, IsOrganizer: false } ? text.Say("OrganisedBy", organizer.Name ?? organizer.Address) : null
        ];
        return string.Join(", ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    public static string Reminder(this MailText text, int? minutes, bool isAllDay) => (minutes, isAllDay) switch
    {
        (null, _) => text["Calendar.Reminder.none"],
        (-540, true) => text["Calendar.Reminder.sameDay"],
        ( > 0 and var before, true) when (before + 540) % 1440 == 0 => text.Say(before + 540 == 1440 ? "Reminder.dayBefore" : "Reminder.daysBefore", (before + 540) / 1440),
        (0, _) => text["Calendar.Reminder.atStart"],
        ( < 0 and var after, _) => text.Say("Reminder.after", text.Length(-after)),
        (var before, _) => text.Say("Reminder.before", text.Length(before.Value))
    };

    /// <summary>A number of minutes in the largest unit that fits.</summary>
    public static string Length(this MailText text, int minutes) => minutes switch
    {
        >= 10_080 when minutes % 10_080 == 0 => text.Count("Weeks", minutes / 10_080),
        >= 1440 when minutes % 1440 == 0 => text.Count("Days", minutes / 1440),
        >= 60 when minutes % 60 == 0 => text.Count("Hours", minutes / 60),
        _ => text.Count("Minutes", minutes)
    };

    /// <summary>How far away the start is: "in 10 minutes", "now", "5 minutes ago".</summary>
    public static string Distance(this MailText text, DateTime start, DateTime now)
    {
        var minutes = (int)Math.Round((start - now).TotalMinutes);
        var length = Math.Abs(minutes) switch
        {
            >= 2880 and var many => text.Count("Days", many / 1440),
            >= 120 and var many => text.Count("Hours", many / 60),
            var few => text.Count("Minutes", few)
        };
        return minutes == 0 ? text["Calendar.Now"] : text.Say(minutes > 0 ? "In" : "Ago", length);
    }

    /// <summary>What went wrong, in words somebody can act on.</summary>
    /// <param name="hasRooms">Then a refusal is most likely about one of them.</param>
    public static string Problem(this MailText text, EventResult result, bool hasRooms = false) => result.Code switch
    {
        ProblemCodes.StateMismatch => text["Calendar.Problem.changed"],
        ProblemCodes.NotFound => text["Calendar.Problem.gone"],
        ProblemCodes.PermissionDenied => result.Detail is { } detail ? text.Say(hasRooms ? "Problem.room" : "Problem.deniedBecause", Said(detail)) : text["Calendar.Problem.denied"],
        ProblemCodes.UnsupportedByAccount => text["Calendar.Problem.unsupported"],
        ProblemCodes.RecurrenceUnsupported => text["Calendar.Problem.recurrence"],
        ProblemCodes.ValidationFailed => text["Calendar.Problem.invalid"],
        ProblemCodes.ProviderRefused => result.Detail is { } detail ? text.Say("Problem.refusedBecause", Said(detail)) : text["Calendar.Problem.refused"],
        _ => text["Calendar.Problem.unreachable"]
    };

    /// <summary>"HTTP 409: " in front of a sentence helps nobody who reads it here.</summary>
    private static string Said(string detail) => detail.StartsWith("HTTP ", StringComparison.Ordinal) && detail.IndexOf(": ", StringComparison.Ordinal) is > 0 and var colon ? detail[(colon + 2)..] : detail;

    /// <summary>Why the calendars of a source are out of date.</summary>
    public static string Describe(this MailText text, CalendarSourceSummary source) => string.Join(' ', new[]
    {
        source.ReadAt is { } readAt ? text.Say("Source.stale", readAt.ToLocalTime().ToString("g", text.Culture)) : text["Calendar.Source.neverRead"],
        source.Problem switch
        {
            null => null,

            // It was reached before, so nothing is wrong with the address itself.
            ProblemCodes.ProviderUnreachable => text["Calendar.Source.Problem.noAnswer"],
            var code => text.SourceProblem(code, source.Kind)
        }
    }.Where(part => part is not null));

    /// <param name="kind">Of the source: <c>web</c>, <c>server</c> or <c>file</c>.</param>
    public static string SourceProblem(this MailText text, string code, string kind) => code switch
    {
        ProblemCodes.ValidationFailed => text["Calendar.Source.Problem.address"],
        ProblemCodes.CredentialsRefused => text[kind == "web" ? "Calendar.Source.Problem.private" : "Calendar.Source.Problem.password"],
        ProblemCodes.NoCalendar => text[kind switch { "web" => "Calendar.Source.Problem.noFile", "file" => "Calendar.Import.noFile", _ => "Calendar.Source.Problem.noServer" }],
        ProblemCodes.PolicyViolation => text["Calendar.Source.Problem.own"],
        ProblemCodes.LimitExceeded or ProblemCodes.PayloadTooLarge => text[kind == "file" ? "Calendar.Import.tooMuch" : "Calendar.Source.Problem.tooMuch"],
        ProblemCodes.RateLimited => text["Calendar.Source.Problem.tooOften"],
        ProblemCodes.ProviderUnreachable => text["Calendar.Source.Problem.unreachable"],
        _ => text["Calendar.Source.Problem.other"]
    };

    /// <summary>The message in which somebody asks the organiser for another time. They can change every word of it.</summary>
    public static DraftSeed Proposal(this MailText text, string? title, (DateTime Start, DateTime End) now, (DateTime Start, DateTime End) wanted, bool isAllDay, string name, string zone, TimeProposal target)
    {
        title = string.IsNullOrWhiteSpace(title) ? text["Calendar.NoTitle"] : title;
        return new("new", Subject: text.Say("Propose.subject", title),
            Text: text.Say("Propose.text", title, text.When(now.Start, now.End, isAllDay), text.When(wanted.Start, wanted.End, isAllDay), name),
            Proposal: target with
            {
                Start = isAllDay ? EventTimes.On(DateOnly.FromDateTime(wanted.Start)) : EventTimes.At(wanted.Start, zone),
                End = isAllDay ? EventTimes.On(DateOnly.FromDateTime(wanted.End)) : EventTimes.At(wanted.End, zone),
                Zone = zone
            });
    }

    /// <summary>The message with which somebody passes an event on. The event itself goes along as a file.</summary>
    public static DraftSeed Forwarded(this MailText text, CalendarItem item)
    {
        var summary = item.Event;
        var lines = new[] { text.TitleOf(summary), text.When(item), summary.Location, summary.JoinUrl == summary.Location ? null : summary.JoinUrl };
        return new("new", Subject: text.TitleOf(summary), Text: string.Join('\n', lines.Where(line => !string.IsNullOrWhiteSpace(line))), EventId: summary.EventId, OccurrenceKey: summary.OccurrenceKey);
    }

    /// <summary>The label of the person with this name. Calendars know categories by nothing else.</summary>
    public static Category? FindCategory(this MailText text, ICategoryService categories, string name) =>
        categories.Items.FirstOrDefault(category => text.CategoryName(category).Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The colour of a category for the style sheet, or that of the text if nobody has given it one.</summary>
    public static string StyleOf(this MailText text, ICategoryService categories, string name) => $"--color: {text.FindCategory(categories, name)?.Color ?? "var(--cl-muted)"}";

    public static string Number(this MailText text, int value) => value.ToString(text.Culture);

    private static string Count(this MailText text, string unit, int count) => text.Say(count == 1 ? $"{unit}.1" : unit, count);
}
