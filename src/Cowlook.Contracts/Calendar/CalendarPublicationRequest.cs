using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Detail"><c>busy</c>: when there is something. <c>titles</c>: what it is called as well. <c>everything</c>: also place, notes and links.
/// Of private events nobody gets to see more than the time.</param>
/// <param name="Language">Of the word for a time in which somebody is busy.</param>
/// <param name="IsRenewed">Gives it a new address. The old one leads nowhere from then on.</param>
public sealed record CalendarPublicationRequest(
    [Required, AllowedValues("busy", "titles", "everything")] string Detail,
    [AllowedValues("en", "de")] string Language = "en",
    bool IsRenewed = false);
