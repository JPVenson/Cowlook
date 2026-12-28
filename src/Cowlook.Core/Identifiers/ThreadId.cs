namespace Cowlook.Core.Identifiers;

public readonly record struct ThreadId(Guid Value)
{
    public static ThreadId New() => new(Guid.CreateVersion7());
}
