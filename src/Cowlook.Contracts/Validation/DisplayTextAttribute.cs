using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Accepts one line of visible text, or nothing at all.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class DisplayTextAttribute(int maximum)
    : ValidationAttribute($"Between 1 and {maximum} characters are required, without control characters.")
{
    public int Maximum { get; } = maximum;

    public override bool IsValid(object? value) => value is null
        || (value is string text && text.Length <= Maximum && !string.IsNullOrWhiteSpace(text) && !text.Any(char.IsControl));
}
