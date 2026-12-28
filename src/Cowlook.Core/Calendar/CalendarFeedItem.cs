namespace Cowlook.Core.Calendar;

/// <summary>One event or task, or a series with its exceptions, as a calendar object of its own.</summary>
/// <param name="Name">Made from the UID, so that the entry keeps it as long as it exists.</param>
/// <param name="Version">Changes with the content. The time at which the file was written is no content.</param>
public sealed record CalendarFeedItem(string Name, string Version, string Raw);
