namespace Cowlook.Server.Services;

/// <param name="Address">Where mailcow asks the person to sign in and to confirm.</param>
/// <param name="Correlation">Goes into a short-lived cookie and ties the answer to this browser.</param>
public sealed record StartedSignIn(Uri Address, string Correlation);
