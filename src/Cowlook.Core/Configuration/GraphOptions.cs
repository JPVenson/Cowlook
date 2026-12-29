namespace Cowlook.Core.Configuration;

/// <summary>What cowlook gets from Microsoft Graph for the accounts of one back end. At least one of the three is wanted.</summary>
/// <param name="Contacts">Address books.</param>
/// <param name="Tasks">The lists of Microsoft To Do.</param>
public sealed record GraphOptions(Uri BaseUrl, bool Calendars, bool Contacts, bool Tasks);
