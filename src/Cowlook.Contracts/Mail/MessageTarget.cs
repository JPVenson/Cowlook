namespace Cowlook.Contracts;

/// <summary>What an action applies to. Exactly one of the three is set.</summary>
/// <param name="SourceFolderId">
/// The folder the person was looking at. Messages that are not there any more are left alone, so repeating a request does no harm.
/// </param>
/// <param name="List">Everything a list shows. Such an action cannot be <c>copy</c> or <c>snooze</c>.</param>
public sealed record MessageTarget(
    [IdList(1000)] IReadOnlyList<Guid>? MessageIds = null, [IdList(1000)] IReadOnlyList<Guid>? ThreadIds = null, Guid? SourceFolderId = null,
    MessageListTarget? List = null);
