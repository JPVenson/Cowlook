using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record TrustedSenderRequest([Required, EmailAddress, StringLength(320)] string Address);
