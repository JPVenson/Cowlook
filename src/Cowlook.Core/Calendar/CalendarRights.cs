namespace Cowlook.Core.Calendar;

/// <summary>What somebody may do with a calendar of somebody else.</summary>
/// <param name="Normal">With entries that are neither private nor confidential.</param>
public sealed record CalendarRights(ShareLevel Normal, ShareLevel Private, ShareLevel Confidential, bool CanCreate, bool CanDelete);
