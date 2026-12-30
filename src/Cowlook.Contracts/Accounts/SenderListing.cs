using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Pattern">An address, or a domain with or without <c>*@</c>.</param>
/// <param name="IsTrusted">True if its mail should always arrive, false if it should be refused, null to forget the sender.</param>
public sealed record SenderListing([Required, StringLength(255, MinimumLength = 3)] string Pattern, bool? IsTrusted);
