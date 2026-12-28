using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="CalendarId">Where to store an event that is not in a calendar yet. Null for the default calendar of the account.</param>
public sealed record InvitationAnswerRequest(
    [Required, AllowedValues("accepted", "tentative", "declined")] string Response, [Required, StringLength(64)] string Zone, Guid? CalendarId = null);
