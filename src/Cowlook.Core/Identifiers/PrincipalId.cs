namespace Cowlook.Core.Identifiers;

public readonly record struct PrincipalId(Guid Value)
{
    public static PrincipalId New() => new(Guid.CreateVersion7());
}
