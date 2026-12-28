namespace Cowlook.Core.Mail;

/// <param name="IsAllowed">Null if the server gave no clear answer.</param>
/// <param name="ChecksSenders">False if the server accepted even an address that cannot exist. Null if that was not asked.</param>
public sealed record ProbeResult(bool? IsAllowed, string Reply, bool? ChecksSenders = null);
