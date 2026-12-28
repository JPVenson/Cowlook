using Cowlook.Core.Calendar;

namespace Cowlook.Core.Repositories;

/// <summary>One reminder of an event or a task. Either the distance or the fixed time is set.</summary>
public sealed record ItemReminderDto(string Key, ReminderAction Action, ReminderAnchor Anchor, long? OffsetSeconds, DateTimeOffset? At);
