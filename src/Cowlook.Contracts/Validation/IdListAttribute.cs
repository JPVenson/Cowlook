using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Accepts one to <paramref name="maximum"/> different ids, or no list at all.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class IdListAttribute(int maximum)
    : ValidationAttribute($"Between 1 and {maximum} different ids are required.")
{
    public int Maximum { get; } = maximum;

    public override bool IsValid(object? value) =>
        value is null || (value is IReadOnlyList<Guid> ids && ids.Count > 0 && ids.Count <= Maximum
        && !ids.Contains(Guid.Empty) && ids.Distinct().Count() == ids.Count);
}
