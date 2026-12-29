using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>A reminder to be written.</summary>
/// <param name="Key">The key of an existing reminder, which then stays exactly as it is.</param>
/// <param name="Offset">Distance from the anchor, negative before it.</param>
/// <param name="At">A fixed time instead of a distance. A task without any date can have no other reminder.</param>
/// <param name="Action">The server sends the mail, to the person themselves.</param>
public sealed record ReminderDraft(string? Key, Duration Offset, ReminderAnchor Anchor = ReminderAnchor.Start, Instant? At = null,
    ReminderAction Action = ReminderAction.Display);
