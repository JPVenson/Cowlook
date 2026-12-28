namespace Cowlook.Server.Http;

/// <summary>Marks a write that can be made conditional on a version.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class AcceptsIfMatchAttribute : Attribute
{
    /// <summary>Whether the write is refused without it.</summary>
    public bool IsRequired { get; init; }
}
