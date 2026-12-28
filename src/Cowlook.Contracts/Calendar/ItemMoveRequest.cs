namespace Cowlook.Contracts;

/// <summary>Moves a whole event or task into another calendar of the same account. It keeps its id.</summary>
public sealed record ItemMoveRequest([NotEmptyId] Guid CalendarId);
