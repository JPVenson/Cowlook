using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Address">Whose key is wanted. The server of the domain learns that somebody asks.</param>
public sealed record KeyLookUpRequest([Required, EmailAddress, StringLength(320)] string Address);
