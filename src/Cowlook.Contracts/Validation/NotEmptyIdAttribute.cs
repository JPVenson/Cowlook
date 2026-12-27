using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Refuses the all-zero id, which a missing property would otherwise become.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class NotEmptyIdAttribute() : ValidationAttribute("An id is required.")
{
    public override bool IsValid(object? value) => value is Guid id && id != Guid.Empty;
}
