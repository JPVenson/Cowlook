namespace Cowlook.Server.Services.Mail;

/// <summary>A link of a message that does not lead where it seems to.</summary>
/// <param name="Address">Where it really leads.</param>
/// <param name="Shown">What the message shows in its place.</param>
/// <param name="Reason">As in <see cref="Contracts.LinkNotice"/>.</param>
public sealed record LeaveLink(string Address, string Shown, string Reason);
