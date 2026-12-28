using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>The invitation of a message as far as it is known. Without a card and without an error it is being read.</summary>
/// <param name="IsBusy">An answer is on its way.</param>
/// <param name="HasError">Reading failed, or the last action if there is a card.</param>
/// <param name="Detail">What the calendar server said about it.</param>
/// <param name="WasApplied">The calendar was brought up to date just by opening the message.</param>
/// <param name="HasAnswered">The person has answered just now.</param>
/// <param name="IsOld">The calendar has changed since the card was read.</param>
public sealed record OpenInvitation(
    InvitationCard? Card = null, bool IsBusy = false, bool HasError = false, string? Detail = null, bool WasApplied = false, bool HasAnswered = false, bool IsOld = false);
