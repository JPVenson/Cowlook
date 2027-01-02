namespace Cowlook.Contracts;

/// <param name="IsVerified">False if the mail server found that the report does not come from who it says. Then it counts for nothing.</param>
public sealed record DmarcReportSummary(string Reporter, DateTimeOffset Begin, DateTimeOffset End, long Messages, long Failed, bool IsVerified);
