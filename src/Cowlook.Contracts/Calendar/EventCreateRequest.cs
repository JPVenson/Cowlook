using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Id">Made by the client with <c>Guid.CreateVersion7()</c>. The same request again answers with the same event.</param>
/// <param name="Zone">IANA id of the display zone, for the answer.</param>
public sealed record EventCreateRequest(
    [NotEmptyId] Guid Id, [NotEmptyId] Guid CalendarId, [Required] EventDraft Event, [Required, StringLength(64)] string Zone);
