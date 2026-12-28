namespace Cowlook.Core.Broker;

/// <param name="Mailboxes">How many were looked at.</param>
/// <param name="SwitchedOff">App passwords that stayed, because their owners keep cowlook out with them.</param>
/// <param name="Failed">Mailboxes for which mailcow did not do what was asked.</param>
/// <param name="Problem">Why it ended early, or null.</param>
public sealed record SweepResult(int Mailboxes = 0, int Removed = 0, int SwitchedOff = 0, int Failed = 0, string? Problem = null);
