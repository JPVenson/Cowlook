namespace Cowlook.Core.Configuration;

/// <param name="TracedAccounts">Mailboxes whose protocol commands are written down, without credentials.</param>
public sealed record DiagnosticsOptions(IReadOnlyList<string> TracedAccounts);
