using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;

namespace Cowlook.Core.Mail;

/// <summary>
/// One connection to the mailbox of one account. It does one thing at a time: the caller waits for a call before it makes the
/// next one, and does not cancel a running one.
/// </summary>
/// <exception cref="BackEndUnavailableException">The server cannot be reached or broke the connection.</exception>
/// <exception cref="FolderChangedException">The folder is gone or numbered anew. Reading it again helps.</exception>
/// <exception cref="BackEndRefusedException">The server said no.</exception>
public interface IMailStore : IAsyncDisposable
{
    bool IsConnected { get; }

    /// <exception cref="CredentialRefusedException">The server does not accept the credential. Do not try the same one again.</exception>
    Task ConnectAsync(BackEndCredential credential, CancellationToken cancellationToken);

    Task<IReadOnlyList<RemoteFolder>> ListFoldersAsync(CancellationToken cancellationToken);

    /// <summary>What the path of every folder of somebody else begins with, whether there is one or not. Empty if the server has no such folders.</summary>
    IReadOnlyList<string> ForeignRoots { get; }

    /// <summary>Reads what happened since the cursor. Without one it reads the newest messages.</summary>
    /// <param name="isPassingOver">Goes past the messages without reading them, because the server cannot read them itself.</param>
    Task<FolderStep> ReadChangesAsync(string path, FolderCursor? cursor, int limit, CancellationToken cancellationToken, bool isPassingOver = false);

    /// <summary>Reads the next messages below what the cursor covers, newest first and without previews.</summary>
    /// <param name="isPassingOver">Goes past the messages without reading them, because the server cannot read them itself.</param>
    Task<FolderStep> ReadOlderAsync(string path, FolderCursor cursor, int limit, CancellationToken cancellationToken, bool isPassingOver = false);

    /// <summary>Reads the marks of every message the cursor covers, to compare them with what is known.</summary>
    Task<IReadOnlyList<RemoteMarks>> ReadMarksAsync(string path, FolderCursor cursor, CancellationToken cancellationToken);

    Task<IReadOnlyList<RemoteMessage>> ReadMessagesAsync(RemoteLocation location, bool withPreview, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<long, string>> ReadPreviewsAsync(RemoteLocation location, CancellationToken cancellationToken);

    /// <summary>Copies the message as it is stored. The read mark does not change.</summary>
    Task ReadContentAsync(string path, long uidValidity, long uid, Stream target, CancellationToken cancellationToken);

    /// <summary>How much of the mailbox is used and how much there may be, in bytes. Null for what the server does not tell.</summary>
    Task<(long? Used, long? Limit)> ReadQuotaAsync(CancellationToken cancellationToken);

    /// <summary>Messages whose text contains all of the words, newest first.</summary>
    Task<IReadOnlyList<long>> SearchAsync(string path, string text, int limit, CancellationToken cancellationToken);

    /// <summary>Messages that contain a text in one header, or in their own text. All of them, in no particular order.</summary>
    /// <param name="header">Name of the header, or null for the text.</param>
    Task<IReadOnlyList<long>> SearchPartAsync(string path, string? header, string text, CancellationToken cancellationToken);

    /// <summary>Messages that came into the folder before a day, whatever their own date says.</summary>
    /// <param name="uidValidity">The numbering the caller knows, or null for any.</param>
    /// <returns>Null if the server does not note that (RFC 8514).</returns>
    Task<IReadOnlyList<long>?> SearchStoredBeforeAsync(string path, long? uidValidity, DateTimeOffset before, CancellationToken cancellationToken);

    /// <summary>Finds a message by its Message-ID.</summary>
    Task<long?> FindAsync(string path, string messageId, CancellationToken cancellationToken);

    /// <summary>All messages at the server, also those nobody has read yet.</summary>
    Task<IReadOnlyList<long>> ListUidsAsync(string path, bool onlyUnread, CancellationToken cancellationToken);

    Task ChangeMarksAsync(RemoteLocation location, MarkChange change, CancellationToken cancellationToken);

    Task<RelocationResult> MoveAsync(RemoteLocation location, string targetPath, CancellationToken cancellationToken);

    Task<RelocationResult> CopyAsync(RemoteLocation location, string targetPath, CancellationToken cancellationToken);

    /// <summary>Removes exactly these messages for good.</summary>
    Task DeleteAsync(RemoteLocation location, CancellationToken cancellationToken);

    /// <param name="isDraft">Whether the message is unfinished.</param>
    /// <param name="isRead">Whether the person knows it already.</param>
    Task<AppendedMessage> AppendAsync(
        string path, Stream message, bool isDraft, DateTimeOffset receivedAt, CancellationToken cancellationToken, bool isRead = true);

    /// <param name="parentPath">Null for the top level.</param>
    /// <returns>The path of the new folder.</returns>
    Task<string> CreateFolderAsync(string? parentPath, string name, CancellationToken cancellationToken);

    /// <returns>The new path.</returns>
    Task<string> MoveFolderAsync(string path, string? newParentPath, string newName, CancellationToken cancellationToken);

    /// <summary>Deletes the folder with everything below it.</summary>
    Task DeleteFolderAsync(string path, CancellationToken cancellationToken);

    /// <summary>Who may do what in the folder. The owner is in the list too.</summary>
    /// <exception cref="NotSupportedException">The server has no rights.</exception>
    Task<IReadOnlyList<FolderGrant>> ListGrantsAsync(string path, CancellationToken cancellationToken);

    /// <summary>Gives somebody exactly these rights in all of the folders, or takes everything away. It can be repeated.</summary>
    /// <param name="rights"><see cref="FolderRights.None"/> removes the entry.</param>
    /// <exception cref="NotSupportedException">The server has no rights.</exception>
    Task SetGrantAsync(IReadOnlyList<string> paths, string person, FolderRights rights, CancellationToken cancellationToken);

    /// <summary>
    /// Waits until something happens in the inbox, but not longer than the time given. The first call on a connection returns
    /// true at once: it begins to watch, and what came before that is for the caller to find.
    /// </summary>
    /// <returns>Whether something has happened.</returns>
    Task<bool> WaitForChangeAsync(TimeSpan limit, CancellationToken cancellationToken);
}
