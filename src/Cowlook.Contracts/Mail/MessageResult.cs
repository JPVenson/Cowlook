namespace Cowlook.Contracts;

/// <param name="FolderId">Where the message is now. Null if it is gone or the server did not say.</param>
/// <param name="PreviousFolderId">Where it was. Moving it back undoes the action.</param>
public sealed record MessageResult(Guid Id, Guid? FolderId, Guid PreviousFolderId);
