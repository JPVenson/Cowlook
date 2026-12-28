using System.Collections;
using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Refuses a list with a <c>null</c> in it, which JSON allows whatever the type says.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class NoNullsAttribute() : ValidationAttribute("The list must not contain null.")
{
    public override bool IsValid(object? value) => value is not IEnumerable items || items.Cast<object?>().All(item => item is not null);
}
