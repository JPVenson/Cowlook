namespace Cowlook.Contracts;

/// <param name="Code">
/// <c>recordMissing</c>, <c>addressMissing</c>, <c>notAuthorized</c>, <c>ownMailFails</c>, <c>silence</c>, <c>unaligned</c>, <c>unknownSenders</c>, <c>dkimMissing</c>, <c>spfMissing</c>, <c>testing</c>, <c>canBeStricter</c>,
/// <c>forgedReports</c> or <c>unreadable</c>.
/// </param>
/// <param name="Level"><c>problem</c>, <c>warning</c> or <c>hint</c>.</param>
/// <param name="Subject">What it is about: a server, a domain, a policy or an entry for the DNS.</param>
/// <param name="Count">Messages, reports or days.</param>
/// <param name="Detail">A second thing it is about.</param>
public sealed record DmarcWarning(string Code, string Level, string? Subject = null, long Count = 0, string? Detail = null);
