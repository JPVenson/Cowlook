namespace Cowlook.Server.Services;

/// <param name="Address">Where the browser goes.</param>
/// <param name="Correlation">For the cookie that ties the answer to this browser.</param>
public sealed record StartedAuthorization(Uri Address, string Correlation);
