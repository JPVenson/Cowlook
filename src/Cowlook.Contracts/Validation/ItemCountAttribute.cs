using System.Collections;
using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Limits the length of a list. A missing list is accepted.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class ItemCountAttribute(int maximum, int minimum = 0)
    : ValidationAttribute($"Between {minimum} and {maximum} entries are allowed.")
{
    public int Maximum { get; } = maximum;

    public int Minimum { get; } = minimum;

    public override bool IsValid(object? value) => value is null || (value is ICollection list && list.Count >= Minimum && list.Count <= Maximum);
}
