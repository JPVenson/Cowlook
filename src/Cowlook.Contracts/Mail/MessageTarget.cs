namespace Cowlook.Contracts;

/// <summary>What an action applies to. Exactly one of the two lists is set.</summary>
/// <param name="SourceFolderId">
/// The folder the person was looking at. Messages that are not there any more are left alone, so repeating a request does no harm.
/// </param>
public sealed record MessageTarget(
    [IdList(1000)] IReadOnlyList<Guid>? MessageIds = null, [IdList(1000)] IReadOnlyList<Guid>? ThreadIds = null, Guid? SourceFolderId = null);
