using Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Finds out whether somebody else has changed what an edit is about to change (architecture/09, 9.4).</summary>
internal static class EventComparison
{
    public static bool ConcernsSame(EventPatch patch, CalendarEvent? before, CalendarEvent? after)
    {
        if (before is null || after is null)
        {
            return true;
        }

        return (patch.Title is not null && before.Title != after.Title)
            || (patch.Times is not null && (!IsSame(before.Start, after.Start) || !IsSame(before.End, after.End)))
            || (patch.Location is not null && before.Location != after.Location)
            || (patch.Description is not null && before.Description != after.Description)
            || (patch.ShowAs is not null && before.ShowAs != after.ShowAs)
            || (patch.Classification is not null && before.Classification != after.Classification)
            || (patch.Status is not null && before.Status != after.Status)
            || (patch.JoinUrl is not null && before.JoinUrl != after.JoinUrl)
            || (patch.Links is not null && !before.Attachments.SequenceEqual(after.Attachments))
            || (patch.Categories is not null && !before.Categories.SequenceEqual(after.Categories))
            || (patch.Reminders is not null && !before.Reminders.SequenceEqual(after.Reminders))
            || (patch.Attendees is not null && !before.Attendees.Select(person => person.Address).SequenceEqual(after.Attendees.Select(person => person.Address)))
            || ((patch.Recurrence is not null || patch.Times is not null) && !HasSameRule(before, after));
    }

    public static bool ConcernsSame(TaskPatch patch, CalendarTask? before, CalendarTask? after)
    {
        if (before is null || after is null)
        {
            return true;
        }

        return (patch.Title is not null && before.Title != after.Title)
            || (patch.Description is not null && before.Description != after.Description)
            || (patch.Start is not null && !IsSame(before.Start, after.Start))
            || (patch.Due is not null && !IsSame(before.Due, after.Due))
            || (patch.Status is not null && before.Status != after.Status)
            || (patch.Priority is not null && before.Priority != after.Priority)
            || (patch.Categories is not null && !before.Categories.SequenceEqual(after.Categories))
            || (patch.Reminders is not null && !before.Reminders.SequenceEqual(after.Reminders))
            || (patch.Recurrence is not null && !HasSameRule(before, after));
    }

    /// <summary>Whether two texts are the same event at the same time, whatever else a server has changed in them.</summary>
    public static bool IsSameEvent(ParsedCalendarObject left, ParsedCalendarObject right) => left.Uid == right.Uid
        && left.Main is CalendarEvent first && right.Main is CalendarEvent second && IsSame(first.Start, second.Start) && IsSame(first.End, second.End);

    private static bool HasSameRule(CalendarItem before, CalendarItem after) =>
        (before.Recurrence?.RuleTexts ?? []).SequenceEqual(after.Recurrence?.RuleTexts ?? []);

    private static bool IsSame(EventTime? left, EventTime? right) =>
        left is null || right is null ? left == right : left.Kind == right.Kind && left.Nominal == right.Nominal && Equals(left.Zone, right.Zone);
}
