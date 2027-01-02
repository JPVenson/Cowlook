using System.Net;

namespace Cowlook.Core.Dmarc;

/// <summary>Messages of one sender that were treated alike.</summary>
/// <param name="Disposition">What the reporter did with them: <c>none</c>, <c>quarantine</c> or <c>reject</c>.</param>
/// <param name="IsDkimAligned">A valid signature of the domain in From.</param>
/// <param name="IsSpfAligned">The server may send for the domain in From.</param>
/// <param name="DkimDomain">Whose signature it was, whatever domain that is. Null without one.</param>
/// <param name="DkimResult"><c>pass</c>, <c>fail</c>, <c>none</c> and the others of RFC 8601.</param>
/// <param name="Override">Why the reporter did not do what the policy asks for, for example <c>mailing_list</c>.</param>
public sealed record DmarcRecord(
    IPAddress Source, long Count, string Disposition, bool IsDkimAligned, bool IsSpfAligned, string HeaderFrom,
    string? DkimDomain = null, string? DkimSelector = null, string DkimResult = "none", string? SpfDomain = null, string SpfResult = "none", string? Override = null);
