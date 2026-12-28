using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Accepts what mail servers accept as the name of one folder.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class FolderNameAttribute() : ValidationAttribute("Between 1 and 100 characters are required, without / and control characters.")
{
    public override bool IsValid(object? value) => value is null || (value is string { Length: > 0 and <= 100 } name && name.Trim() == name
        && !name.Any(sign => char.IsControl(sign) || sign is '/' or '\\' or '%' or '*') && name is not ("." or ".."));
}
