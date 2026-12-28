using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Adds a calendar of a colleague to those of this person.</summary>
/// <param name="Owner">Address of the colleague.</param>
/// <param name="Key">Of the <see cref="SharedCalendar"/>.</param>
public sealed record SharedCalendarRequest([NotEmptyId] Guid AccountId, [Required, DisplayText(320)] string Owner, [Required, DisplayText(200)] string Key);
