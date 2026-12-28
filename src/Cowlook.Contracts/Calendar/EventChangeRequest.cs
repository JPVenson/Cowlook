using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Zone">IANA id of the display zone, for the answer.</param>
/// <param name="Scope"><c>all</c>: the single event or the whole series. <c>this</c>: one occurrence. <c>following</c>: this and all later ones.</param>
/// <param name="OccurrenceKey">Needed for <c>this</c> and <c>following</c>.</param>
/// <param name="NewEventId">For <c>following</c>: the id of the new series, made by the client.</param>
/// <param name="Exceptions">
/// What happens to changed and deleted occurrences when the start or the pattern changes. <c>fail</c> answers with
/// <c>exceptions-affected</c>. <c>shift</c> moves them along, if only the time of day changes. <c>drop</c> gives them up.
/// </param>
/// <param name="StopRepeating">Turns the series into its first event.</param>
public sealed record EventChangeRequest(
    [Required] EventPatch Set,
    [Required, StringLength(64)] string Zone,
    [AllowedValues("all", "this", "following")] string Scope = "all",
    [StringLength(20)] string? OccurrenceKey = null,
    Guid? NewEventId = null,
    [AllowedValues("fail", "shift", "drop")] string Exceptions = "fail",
    bool StopRepeating = false);
