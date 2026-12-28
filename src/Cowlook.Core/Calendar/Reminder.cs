using NodaTime;

namespace Cowlook.Core.Calendar;

/// <param name="Key">Identifies the reminder inside its item, for snooze, dismiss and edits.</param>
/// <param name="Offset">Distance from the anchor, negative before it. Null for a fixed time.</param>
/// <param name="At">A fixed time. Null for a relative reminder.</param>
public sealed record Reminder(string Key, ReminderAction Action, ReminderAnchor Anchor, Duration? Offset, Instant? At);
