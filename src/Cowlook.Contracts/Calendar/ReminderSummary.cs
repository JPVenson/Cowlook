namespace Cowlook.Contracts;

/// <summary>A reminder of an event or a task. Exactly one of the two times is there.</summary>
/// <param name="Key">Send it back with a change to keep this reminder as it is.</param>
/// <param name="Action"><c>display</c>, or <c>email</c> for one that another program made.</param>
/// <param name="MinutesBefore">
/// Counts back from the start, or from the due time of a task. For a whole day it counts from midnight in the display zone,
/// so 900 is "the day before at 9:00" and -540 is "on the day at 9:00".
/// </param>
/// <param name="FromEnd"><paramref name="MinutesBefore"/> counts from the end of the event.</param>
/// <param name="At">A fixed time.</param>
public sealed record ReminderSummary(string Key, string Action, int? MinutesBefore, bool FromEnd, DateTimeOffset? At);
