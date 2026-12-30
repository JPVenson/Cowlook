using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>What is null stays as it is.</summary>
public sealed record MailFetchPatch(bool? IsActive = null, [StringLength(255, MinimumLength = 1)] string? Password = null)
{
    /// <summary>Not the password, which would end in a log otherwise.</summary>
    public override string ToString() => $"{IsActive}";
}
