using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The messages somebody is writing in this window: opening, keeping them saved, and sending.</summary>
public interface IComposeService
{
    event Action? Changed;

    IReadOnlyList<ComposeSession> Sessions { get; }

    /// <summary>The one on the screen, or null. The others wait in their tabs.</summary>
    ComposeSession? Active { get; }

    bool HasOpenError { get; }

    /// <summary>Opens a new message, an answer, or a message of the Drafts folder.</summary>
    Task OpenAsync(DraftSeed seed);

    /// <summary>Opens a stored draft.</summary>
    Task OpenAsync(Guid draftId);

    void Activate(ComposeSession session);

    /// <summary>Saves the active message and leaves it in its tab.</summary>
    Task ParkAsync();

    /// <summary>Notes a change. It is saved a few seconds after the last one.</summary>
    void Edit(ComposeSession session, Func<DraftContent, DraftContent> change);

    /// <summary>The person has read why the last attempt did not work, or has done something about it.</summary>
    void ForgetProblem(ComposeSession session);

    /// <summary>Changes who the message is from and asks the mail server about an address nobody has used yet.</summary>
    Task SetSenderAsync(ComposeSession session, MailAddress sender, bool checksAgain = false);

    /// <returns>Whether everything is stored.</returns>
    Task<bool> SaveAsync(ComposeSession session);

    /// <summary>Takes all formatting out, or lets the person format again. The server makes the text, and the editor shows it.</summary>
    /// <returns>False if it could not be stored. Then everything stays as it is.</returns>
    Task<bool> SetPlainTextAsync(ComposeSession session, bool isPlainText);

    /// <summary>Notes that the person writes the HTML itself, so that the message comes back like that from its tab.</summary>
    void ShowHtml(ComposeSession session, bool isShown);

    /// <summary>Asks what of a text can be sent. Nothing is stored.</summary>
    /// <param name="draftId">The message it is for, or null for a signature or a template.</param>
    /// <returns>The text, or why there is none: a code of <see cref="ProblemCodes"/>, or <c>offline</c>.</returns>
    Task<(CleanedText? Text, string? Problem)> CleanHtmlAsync(string html, Guid? draftId, CancellationToken cancellationToken);

    /// <summary>Finds out where pictures from the Internet can be shown to whoever writes a text with them.</summary>
    /// <returns>An address for each, null for what is not shown, or nothing at all without an answer.</returns>
    Task<IReadOnlyList<string?>> ShowPicturesAsync(IReadOnlyList<string> addresses);

    /// <summary>Ends a conflict: either this version replaces the other, or the other way round.</summary>
    Task ResolveConflictAsync(ComposeSession session, bool keepsMine);

    /// <summary>Saves and closes. Whatever was never touched leaves nothing behind.</summary>
    /// <returns>False if it could not be saved and is therefore still open.</returns>
    Task<bool> CloseAsync(ComposeSession session);

    Task DiscardAsync(ComposeSession session);

    /// <summary>Lets go of a saved message that goes on in a window of its own.</summary>
    void HandOver(ComposeSession session);

    /// <summary>The largest message the mail server takes, or null if that is not known.</summary>
    long? MaxMessageBytes { get; }

    /// <summary>The size of the largest file for which the message still has room.</summary>
    long FindRoom(ComposeSession session);

    UploadTarget BeginUpload(ComposeSession session, UploadItem item);

    void NoteProgress(ComposeSession session, int key, int percent);

    /// <param name="attachment">What the server stored, or null if it failed.</param>
    void EndUpload(ComposeSession session, int key, DraftAttachment? attachment, string? problem);

    void ForgetUpload(ComposeSession session, int key);

    /// <summary>Lets messages go along as files.</summary>
    /// <returns>Whether it worked.</returns>
    Task<bool> AttachMessagesAsync(ComposeSession session, IReadOnlyList<Guid> messageIds);

    Task RemoveAttachmentAsync(ComposeSession session, DraftAttachment attachment);

    /// <returns>True if the server has it. The session is closed then.</returns>
    Task<bool> SendAsync(ComposeSession session, DateTimeOffset? sendAt = null);

    /// <summary>Something about drafts has changed on the server.</summary>
    Task RefreshAsync();

    /// <summary>Drafts no other device sees, because the mail server does not take them.</summary>
    Task<IReadOnlyList<Draft>> FindOnlyHereAsync();
}
