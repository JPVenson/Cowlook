namespace Cowlook.Core.Identifiers;

public readonly record struct ContactId(Guid Value)
{
    public static ContactId New() => new(Guid.CreateVersion7());
}
