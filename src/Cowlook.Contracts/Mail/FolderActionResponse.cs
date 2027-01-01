namespace Cowlook.Contracts;

/// <param name="Done">Number of messages the action has changed.</param>
/// <param name="UndoId">Takes the action back for the next hour, see <c>actions/undo-mark-all-read</c>. Null if that is not possible or there was nothing to do.</param>
public sealed record FolderActionResponse(int Done, Guid? UndoId = null);
