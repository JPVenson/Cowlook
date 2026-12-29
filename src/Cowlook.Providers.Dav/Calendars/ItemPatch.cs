using Cowlook.Core.Calendar;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>The fields of events and tasks in one form, so that both are written by the same code.</summary>
internal sealed record ItemPatch
{
    public Change<EventTime?>? Start { get; init; }

    /// <summary>The end of an event or the due time of a task.</summary>
    public Change<EventTime?>? End { get; init; }

    public Change<string?>? Title { get; init; }

    public Change<string?>? Location { get; init; }

    public Change<string?>? Description { get; init; }

    public ShowAs? ShowAs { get; init; }

    public Classification? Classification { get; init; }

    public EventStatus? EventStatus { get; init; }

    public TaskProgress? TaskProgress { get; init; }

    public Change<int?>? PercentComplete { get; init; }

    public int? Priority { get; init; }

    public IReadOnlyList<string>? Categories { get; init; }

    public Change<string?>? JoinUrl { get; init; }

    public IReadOnlyList<LinkDraft>? Links { get; init; }

    public IReadOnlyList<ReminderDraft>? Reminders { get; init; }

    public Change<RecurrenceDraft?>? Recurrence { get; init; }

    public IReadOnlyList<AttendeeDraft>? Attendees { get; init; }

    public Participant? Organizer { get; init; }

    public static ItemPatch From(EventPatch patch) => new()
    {
        Start = patch.Times is { } times ? new(times.Start) : null,
        End = patch.Times is { } both ? new(both.End) : null,
        Title = patch.Title,
        Location = patch.Location,
        Description = patch.Description,
        ShowAs = patch.ShowAs,
        Classification = patch.Classification,
        EventStatus = patch.Status,
        JoinUrl = patch.JoinUrl,
        Links = patch.Links,
        Categories = patch.Categories,
        Reminders = patch.Reminders,
        Recurrence = patch.Recurrence,
        Attendees = patch.Attendees,
        Organizer = patch.Organizer
    };

    public static ItemPatch From(TaskPatch patch) => new()
    {
        Start = patch.Start,
        End = patch.Due,
        Title = patch.Title,
        Description = patch.Description,
        Classification = patch.Classification,
        TaskProgress = patch.Status,
        PercentComplete = patch.PercentComplete,
        Priority = patch.Priority,
        Categories = patch.Categories,
        Reminders = patch.Reminders,
        Recurrence = patch.Recurrence
    };

    public static ItemPatch From(EventDraft draft) => new()
    {
        Start = new(draft.Start),
        End = new(draft.End),
        Title = draft.Title,
        Location = draft.Location,
        Description = draft.Description,
        ShowAs = draft.ShowAs,
        JoinUrl = draft.JoinUrl is null ? null : new(draft.JoinUrl),
        Links = draft.Links,
        Classification = draft.Classification,
        Categories = draft.Categories,
        Reminders = draft.Reminders,
        Recurrence = draft.Recurrence is null ? null : new(draft.Recurrence),
        Attendees = draft.Attendees,
        Organizer = draft.Organizer
    };

    public static ItemPatch From(TaskDraft draft) => new()
    {
        Start = new(draft.Start),
        End = new(draft.Due),
        Title = draft.Title,
        Description = draft.Description,
        Classification = draft.Classification,
        TaskProgress = draft.Status,
        PercentComplete = draft.PercentComplete is null || draft.Status == Core.Calendar.TaskProgress.Completed ? null : new(draft.PercentComplete),
        Priority = draft.Priority,
        Categories = draft.Categories,
        Reminders = draft.Reminders,
        Recurrence = draft.Recurrence is null ? null : new(draft.Recurrence)
    };
}
