using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Asks when people of the same mail server are busy, to find a time for a meeting.</summary>
/// <param name="People">Their addresses, with the person's own if it matters. At most 50.</param>
/// <param name="To">The last day, at most 31 days after the first.</param>
/// <param name="Zone">IANA id of the zone the days are meant in, and the answer is written in.</param>
public sealed record BusyQuery(
    Guid AccountId, [Required] IReadOnlyList<string> People, DateOnly From, DateOnly To, [Required, StringLength(64)] string Zone);
