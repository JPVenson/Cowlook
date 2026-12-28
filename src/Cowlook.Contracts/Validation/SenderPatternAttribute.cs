using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Accepts an address, <c>*@domain</c> for every address of a domain, or <c>*</c> for every address.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class SenderPatternAttribute() : ValidationAttribute("An address, *@domain or * is required.")
{
    private static readonly EmailAddressAttribute Address = new();

    public override bool IsValid(object? value) => value is null or "*" || (value is string text && Address.IsValid(text) && text.LastIndexOf('*') <= 0
        && (text[0] != '*' || text.StartsWith("*@", StringComparison.Ordinal)));
}
