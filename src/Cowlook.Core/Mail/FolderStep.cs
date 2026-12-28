namespace Cowlook.Core.Mail;

/// <summary>One bounded step of reading a folder.</summary>
/// <param name="IsReset">The server has numbered its messages anew. Everything known about the folder is void.</param>
/// <param name="Marks">Changed marks. A UID that is not known means nothing.</param>
/// <param name="Total">Number of messages at the server.</param>
/// <param name="HasMore">Whether newer messages wait for the next step.</param>
public sealed record FolderStep(
    FolderCursor Cursor,
    bool IsReset,
    IReadOnlyList<RemoteMessage> Messages,
    IReadOnlyList<RemoteMarks> Marks,
    IReadOnlyList<long> Removed,
    int Total,
    bool HasMore = false);
