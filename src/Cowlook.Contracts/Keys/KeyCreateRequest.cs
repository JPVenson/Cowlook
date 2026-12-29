using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Makes an OpenPGP key. It ends after some years, so that a forgotten one does not live for ever.</summary>
public sealed record KeyCreateRequest(
    [Required(AllowEmptyStrings = true), StringLength(200)] string Name, [Required, EmailAddress, StringLength(320)] string Address,
    [Required, StringLength(200, MinimumLength = KeyImportRequest.ShortestPassphrase)] string Passphrase);
