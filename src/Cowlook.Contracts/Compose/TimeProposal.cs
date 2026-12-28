using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Another time for a meeting. The message that takes it to the organiser can be written like any other.</summary>
/// <param name="Zone">IANA id of the display zone.</param>
/// <param name="EventId">The meeting in the calendar. Either this or <paramref name="InvitationMessageId"/> is needed.</param>
/// <param name="OccurrenceKey">Which occurrence of a series, or null for all of it.</param>
/// <param name="InvitationMessageId">The message with the invitation, for a meeting that is in no calendar yet.</param>
public sealed record TimeProposal(
    [Required] EventTime Start, [Required] EventTime End, [Required, StringLength(64)] string Zone, Guid? EventId = null, [StringLength(20)] string? OccurrenceKey = null, Guid? InvitationMessageId = null);
