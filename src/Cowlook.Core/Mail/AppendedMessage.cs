namespace Cowlook.Core.Mail;

/// <summary>Where a stored message is, as far as the server says it.</summary>
public sealed record AppendedMessage(long? UidValidity, long? Uid);
