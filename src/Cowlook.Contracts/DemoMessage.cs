namespace Cowlook.Contracts;

using System.ComponentModel.DataAnnotations;

// Only synthetic plain text is permitted here. Provider content belongs in the isolated mail frame.
public sealed record DemoMessage(
    Guid Id, string Sender, string Address, string Subject, string Preview, DateTimeOffset ReceivedAt,
    bool IsUnread, bool IsFlagged, string Body, bool IsPinned = false, string? ConversationId = null);

public sealed record DemoQuery(
    Guid FolderId,
    [property: StringLength(512)] string Search = "",
    [property: RegularExpression("all|unread|flagged")] string Filter = "all");

public sealed record DemoWindow(IReadOnlyList<DemoMessage> Items);

public sealed record DemoFolders(IReadOnlyList<FolderSummary> Items);

public sealed record DemoMessageAction(
    Guid FolderId,
    [property: Required] IReadOnlyList<Guid> Ids,
    [property: Required, RegularExpression("read|unread|flag|unflag|pin|unpin|archive|trash|junk|inbox")] string Action)
{
    public const string Route = "development/messages/actions";

    public bool IsValid() => FolderId != Guid.Empty
        && Ids is { Count: > 0 and <= 100 }
        && !Ids.Contains(Guid.Empty)
        && Ids.Distinct().Count() == Ids.Count
        && Action is "read" or "unread" or "flag" or "unflag" or "pin" or "unpin"
            or "archive" or "trash" or "junk" or "inbox";
}

public sealed record DemoMessageActionResult(int Changed, string? UndoToken = null);

public sealed record DemoUndoAction(Guid FolderId, [property: Required, StringLength(128, MinimumLength = 1)] string UndoToken)
{
    public const string Route = "development/messages/actions/undo";

    public bool IsValid() => FolderId != Guid.Empty && !string.IsNullOrWhiteSpace(UndoToken)
        && UndoToken.Length <= 128;
}
