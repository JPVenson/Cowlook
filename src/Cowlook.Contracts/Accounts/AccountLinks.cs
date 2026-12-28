namespace Cowlook.Contracts;

/// <summary>Addresses of what the mail server has pages of its own for. One that is missing is not offered.</summary>
/// <param name="Settings">The person's own page, with everything else.</param>
/// <param name="Security">Password and second factor.</param>
/// <param name="AppPasswordName">What the app passwords of cowlook are called there.</param>
/// <param name="LegacyCalendar">The calendar of SOGo, which alone refreshes the calendars from the web that were added there.</param>
/// <param name="LegacyWebmail">SOGo, for what cowlook does not have.</param>
public sealed record AccountLinks(
    string? Settings = null, string? Security = null, string? AppPasswords = null, string? AppPasswordName = null, string? SpamFilter = null, string? Quarantine = null, string? LegacyWebmail = null,
    string? LegacyCalendar = null);
