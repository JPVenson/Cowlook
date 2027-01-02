namespace Cowlook.Contracts;

/// <summary>What the reports say about the mail in the name of a domain.</summary>
/// <param name="Setup">Null if nobody has asked for it in this mailbox.</param>
/// <param name="Domains">Those with reports, the one with most mail first.</param>
/// <param name="Domain">The one the rest is about.</param>
/// <param name="Days">Length of the period, which ends today.</param>
/// <param name="Timeline">Without gaps, the oldest first.</param>
/// <param name="Sources">The servers with most mail, at most 100.</param>
/// <param name="Reports">The latest ones, at most 50.</param>
/// <param name="Warnings">The most urgent first.</param>
/// <param name="Record">What the DNS says about the domain now.</param>
public sealed record DmarcOverview(
    DmarcSetup? Setup, IReadOnlyList<string> Domains, string Domain, int Days, DmarcTotals Totals, IReadOnlyList<DmarcSpan> Timeline, IReadOnlyList<DmarcSource> Sources,
    IReadOnlyList<DmarcReportSummary> Reports, IReadOnlyList<DmarcWarning> Warnings, DmarcRecordState Record);
