namespace Cowlook.Contracts;

/// <summary>A message that was held back before it reached the mailbox.</summary>
/// <param name="Sender">As the other server has named it. It can be forged.</param>
/// <param name="Reason"><c>rejected</c>, <c>virus</c>, or <c>junk</c> if a copy lies in the folder for junk as well.</param>
/// <param name="CanRelease">Whether it can be delivered from here. One with a virus is for the administrator.</param>
public sealed record QuarantineItem(int Id, string? Sender, string? Subject, DateTimeOffset HeldAt, double Score, string Reason, bool CanRelease);
