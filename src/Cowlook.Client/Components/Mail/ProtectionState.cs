namespace Cowlook.Client.Components.Mail;

/// <summary>What <see cref="ComposeProtection"/> has found out about a message.</summary>
/// <param name="Hint">A resource key for what stops the message, or null.</param>
/// <param name="LockedKey">The key that would sign needs its passphrase first.</param>
public sealed record ProtectionState(string? Hint = null, Guid? LockedKey = null);
