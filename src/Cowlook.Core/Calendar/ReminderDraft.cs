using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>A reminder to be written. All are shown on screen; cowlook creates no mail reminders.</summary>
/// <param name="Key">The key of an existing reminder, which then stays exactly as it is.</param>
/// <param name="Offset">Distance from the anchor, negative before it.</param>
public sealed record ReminderDraft(string? Key, Duration Offset, ReminderAnchor Anchor = ReminderAnchor.Start);
