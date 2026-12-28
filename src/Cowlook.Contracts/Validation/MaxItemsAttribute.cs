using System.Collections;
using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Limits the length of a list. The attribute of the framework needs reflection, which a trimmed client does not have.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class MaxItemsAttribute(int maximum) : ValidationAttribute($"At most {maximum} entries are allowed.")
{
    public int Maximum { get; } = maximum;

    public override bool IsValid(object? value) => value is null || (value is ICollection list && list.Count <= Maximum)
        || (value is IReadOnlyCollection<object> items && items.Count <= Maximum);
}
