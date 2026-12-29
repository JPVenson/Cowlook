using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A new password for an added account. It is tried before it takes the place of the old one.</summary>
public sealed record AccountPasswordRequest([Required, StringLength(1024)] string Password)
{
    /// <summary>Keeps the password out of logs.</summary>
    public override string ToString() => nameof(AccountPasswordRequest);
}
