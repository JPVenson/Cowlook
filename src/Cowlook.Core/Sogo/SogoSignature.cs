namespace Cowlook.Core.Sogo;

/// <param name="Address">The sender it belongs to.</param>
/// <param name="Text">HTML, or plain text if somebody writes that way. Nobody has looked at it yet.</param>
public sealed record SogoSignature(string Address, string? Name, string? ReplyTo, string Text);
