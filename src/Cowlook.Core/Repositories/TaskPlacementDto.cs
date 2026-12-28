using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>The place of a task in the order by hand. It belongs to the UID, like everything about a task that only cowlook knows.</summary>
public sealed record TaskPlacementDto(CalendarId CalendarId, string Uid, double SortOrder);
