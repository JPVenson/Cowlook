namespace Cowlook.Contracts;

/// <param name="Passed">Messages with a valid signature or an allowed server of the domain.</param>
/// <param name="Failed">All others. Some of them were delivered all the same.</param>
/// <param name="Quarantined">Put into junk by the receivers.</param>
/// <param name="Rejected">Refused by the receivers.</param>
public sealed record DmarcTotals(long Messages, long Passed, long Failed, long Quarantined, long Rejected);
