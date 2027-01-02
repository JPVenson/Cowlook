namespace Cowlook.Contracts;

/// <summary>A server that has sent mail in the name of the domain.</summary>
/// <param name="Host">Its name in the DNS, if it has one and that was found in time.</param>
/// <param name="Kind">
/// <c>passes</c>: at least a part of its mail is known to be of the domain. <c>forwards</c>: it passes on mail of the domain and damages the signature, as mailing lists do.
/// <c>unaligned</c>: it says honestly who it is, but that is another domain, as a service for newsletters would. <c>unknown</c>: nothing speaks for it.
/// </param>
/// <param name="DkimPassed">Messages with a valid signature of the domain.</param>
/// <param name="SpfPassed">Messages the domain allows this server to send.</param>
/// <param name="Identity">The other domain it says it is, for <c>unaligned</c> and <c>forwards</c>.</param>
public sealed record DmarcSource(string Address, string? Host, string Kind, long Messages, long Passed, long DkimPassed, long SpfPassed, long Quarantined, long Rejected, string? Identity, DateOnly LastSeen);
