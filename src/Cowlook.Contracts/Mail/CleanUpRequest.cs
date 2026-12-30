using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Lets the server clean up a folder once a day. The same folder, sender and kind again replaces what was there.</summary>
/// <param name="Sender">Only messages of exactly this address. Null for everything in the folder.</param>
/// <param name="Kind"><c>older</c>: what is older than <paramref name="Days"/>. <c>newest</c>: everything of the sender but the newest message.</param>
public sealed record CleanUpRequest(Guid FolderId, [Required, AllowedValues("older", "newest")] string Kind, [StringLength(320)] string? Sender = null, [Range(1, 3650)] int Days = 10);
