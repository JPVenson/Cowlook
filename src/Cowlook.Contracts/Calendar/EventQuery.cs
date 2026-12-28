using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Asks for everything that happens in a window of time.</summary>
/// <param name="Start">Inclusive.</param>
/// <param name="End">Exclusive, at most 400 days after the start.</param>
/// <param name="Zone">IANA id of the display zone. It decides where whole days and floating times are.</param>
/// <param name="CalendarIds">Null for all visible calendars.</param>
public sealed record EventQuery(
    DateTimeOffset Start,
    DateTimeOffset End,
    [Required, StringLength(64)] string Zone,
    [IdList(200)] IReadOnlyList<Guid>? CalendarIds = null,
    bool IncludeDeclined = false);
