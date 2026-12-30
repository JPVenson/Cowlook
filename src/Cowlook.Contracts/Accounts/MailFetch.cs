namespace Cowlook.Contracts;

/// <summary>Mail that comes from a mailbox somewhere else again and again.</summary>
/// <param name="State">What became of it the last time: <c>waiting</c> for the first time, <c>running</c>, <c>done</c>, <c>credentials</c>, <c>unreachable</c>, <c>full</c> or <c>failed</c>.</param>
/// <param name="MaxAgeDays">Older mail stays where it is. Null for all of it.</param>
/// <param name="Folder">Everything comes below this one. Null for the folders of the same names.</param>
/// <param name="IsActive">Otherwise it pauses.</param>
public sealed record MailFetch(int Id, string SourceName, string UserName, string State, int IntervalMinutes, int? MaxAgeDays, string? Folder, bool IsActive);
