namespace Cowlook.Core.Mail;

/// <summary>One bounded step of reading a folder.</summary>
/// <param name="IsReset">The server has numbered its messages anew. Everything known about the folder is void.</param>
/// <param name="Marks">Changed marks. A UID that is not known means nothing.</param>
/// <param name="Total">Number of messages at the server.</param>
/// <param name="HasMore">Whether newer messages wait for the next step.</param>
/// <param name="TellsRemovals">False if the server does not say which messages are gone. Their number shows it once everything is known.</param>
/// <param name="TellsMarks">False if the server does not say which marks have changed. All of them have to be compared then.</param>
public sealed record FolderStep(
    FolderCursor Cursor,
    bool IsReset,
    IReadOnlyList<RemoteMessage> Messages,
    IReadOnlyList<RemoteMarks> Marks,
    IReadOnlyList<long> Removed,
    int Total,
    bool HasMore = false,
    bool TellsRemovals = true,
    bool TellsMarks = true);
