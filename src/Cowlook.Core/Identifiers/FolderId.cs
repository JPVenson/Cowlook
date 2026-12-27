namespace Cowlook.Core.Identifiers;

public readonly record struct FolderId(Guid Value)
{
    public static FolderId New() => new(Guid.CreateVersion7());
}
