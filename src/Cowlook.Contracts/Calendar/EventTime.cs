using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A start, an end or a due time of a calendar (architecture/05, section 3.5).</summary>
/// <param name="Kind">
/// <c>date</c>: a whole day. <c>zoned</c>: wall-clock time in a zone. <c>utc</c>: an instant. <c>floating</c>: the same wall-clock
/// time everywhere.
/// </param>
/// <param name="Local"><c>yyyy-MM-ddTHH:mm:ss</c>, for <c>zoned</c> and <c>floating</c>.</param>
/// <param name="Zone">IANA id, for <c>zoned</c>.</param>
/// <param name="Utc">The instant. In a request only for <c>utc</c>; an answer has it for <c>zoned</c> as well.</param>
/// <param name="Date">For <c>date</c>. An end is exclusive, a due date is the day itself.</param>
/// <param name="SourceZone">Only in answers: the name another program gave the zone, if it is not the IANA id.</param>
public sealed record EventTime(
    [Required, AllowedValues("date", "zoned", "utc", "floating")] string Kind,
    [StringLength(19)] string? Local = null,
    [StringLength(64)] string? Zone = null,
    DateTimeOffset? Utc = null,
    DateOnly? Date = null,
    string? SourceZone = null);
