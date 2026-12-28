using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Looks for events in all calendars of the person, also in those that are hidden.</summary>
/// <param name="Text">Words that all have to occur in the title, the place, the description, the categories or the names of the people.</param>
/// <param name="Zone">IANA id of the display zone.</param>
public sealed record EventSearch([Required, StringLength(200)] string Text, [Required, StringLength(64)] string Zone);
