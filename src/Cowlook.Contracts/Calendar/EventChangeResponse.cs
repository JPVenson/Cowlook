namespace Cowlook.Contracts;

/// <summary>What the calendar server has stored. It may differ from what was sent.</summary>
/// <param name="Event">The occurrence, the event or the series that was changed.</param>
/// <param name="Following">After a change of "this and all following": the new series. Then <paramref name="Event"/> is the old one, which ends earlier.</param>
public sealed record EventChangeResponse(EventDetail Event, EventDetail? Following = null);
