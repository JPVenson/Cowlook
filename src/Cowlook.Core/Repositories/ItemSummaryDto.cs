using Cowlook.Core.Calendar;

namespace Cowlook.Core.Repositories;

/// <summary>What lists and views show of an event or a task, taken from the text of its object.</summary>
public sealed record ItemSummaryDto
{
    public string Title { get; init; } = "";

    public string? Location { get; init; }

    public EventStatus Status { get; init; }

    public ShowAs ShowAs { get; init; }

    public Classification Classification { get; init; }

    public IReadOnlyList<string> Categories { get; init; } = [];

    public string? JoinUrl { get; init; }

    public string? OrganizerName { get; init; }

    public string? OrganizerAddress { get; init; }

    public ParticipationRole MyRole { get; init; }

    public ResponseStatus MyResponse { get; init; }

    public bool HasAttendees { get; init; }

    public bool HasAttachments { get; init; }

    public IReadOnlyList<ItemReminderDto> Reminders { get; init; } = [];

    /// <summary>Only for a task.</summary>
    public TaskSummaryDto? Task { get; init; }
}
