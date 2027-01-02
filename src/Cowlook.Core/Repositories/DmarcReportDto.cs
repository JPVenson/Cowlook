using Cowlook.Core.Dmarc;

namespace Cowlook.Core.Repositories;

/// <summary>A report without its rows.</summary>
/// <param name="IsVerified">False if the mail server found that it does not come from who it says.</param>
public sealed record DmarcReportDto(Guid Id, string Reporter, DateTimeOffset Begin, DateTimeOffset End, DmarcPolicy Policy, DateTimeOffset ReceivedAt, bool IsVerified, long Messages, long Failed);
