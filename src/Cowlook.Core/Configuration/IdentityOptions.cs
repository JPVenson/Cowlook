namespace Cowlook.Core.Configuration;

/// <param name="AllowFreeFormFrom">Whether a From address may be typed.</param>
/// <param name="AllowUnenforcedSenders">Whether every address is allowed on a mail server that checks none.</param>
/// <param name="AddSenderHeader">Whether mail from another address names the mailbox it came from.</param>
public sealed record IdentityOptions(bool AllowFreeFormFrom, bool AllowUnenforcedSenders, bool AddSenderHeader);
