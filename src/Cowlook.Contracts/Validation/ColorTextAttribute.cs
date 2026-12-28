using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Accepts a colour in the form <c>#RRGGBB</c>.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class ColorTextAttribute() : ValidationAttribute("A colour has the form #RRGGBB.")
{
    public override bool IsValid(object? value) =>
        value is null || (value is string { Length: 7 } text && text[0] == '#' && text.Skip(1).All(char.IsAsciiHexDigit));
}
