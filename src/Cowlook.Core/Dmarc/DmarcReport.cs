namespace Cowlook.Core.Dmarc;

/// <summary>What a mail server tells the owner of a domain about the mail it got in that name during a day (RFC 9990, and RFC 7489 before it).</summary>
/// <param name="Reporter">The organisation, as it calls itself.</param>
/// <param name="ReportId">Unique for the reporter. The same one again is the same report.</param>
/// <param name="IsTruncated">There were more rows than anybody can look at.</param>
public sealed record DmarcReport(
    string Reporter, string ReportId, DateTimeOffset Begin, DateTimeOffset End, DmarcPolicy Policy, IReadOnlyList<DmarcRecord> Records, bool IsTruncated = false);
