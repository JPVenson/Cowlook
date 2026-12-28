namespace Cowlook.Core.Mail;

/// <summary>Messages of one folder as the server numbers them.</summary>
/// <param name="UidValidity">The numbering the UIDs belong to. The server is not asked anything if it has changed.</param>
public sealed record RemoteLocation(string Path, long UidValidity, IReadOnlyList<long> Uids);
