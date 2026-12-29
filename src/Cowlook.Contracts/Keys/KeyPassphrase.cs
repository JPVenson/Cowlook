using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record KeyPassphrase([Required, StringLength(200)] string Passphrase);
