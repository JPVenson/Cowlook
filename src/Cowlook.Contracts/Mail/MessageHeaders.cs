namespace Cowlook.Contracts;

/// <summary>How a message came here.</summary>
/// <param name="Text">The header as it is in the message. Text of strangers: never show it as anything but text.</param>
/// <param name="Authentication">What the own mail server has found out about the sender, or null if it has written nothing.</param>
public sealed record MessageHeaders(string Text, MessageAuthentication? Authentication = null);
