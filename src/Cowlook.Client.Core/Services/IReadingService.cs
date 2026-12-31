using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What is open in the reading pane: one conversation, or one message.</summary>
public interface IReadingService
{
    event Action? Changed;

    /// <summary>Id of the row in the list, or null if nothing is open.</summary>
    Guid? RowId { get; }

    /// <summary>The messages, the latest first.</summary>
    IReadOnlyList<MessageSummary> Messages { get; }
    bool IsLoading { get; }
    bool HasError { get; }

    /// <summary>The message of the conversation somebody has chosen, or null if they took the conversation as a whole.</summary>
    Guid? WantedMessage { get; }

    /// <summary>Whether a message shows its body. The latest and every unread one do so from the start.</summary>
    bool IsExpanded(Guid messageId);

    /// <summary>The body of a message that is open. Asking for it starts fetching it.</summary>
    OpenBody GetBody(Guid messageId);

    /// <summary>What a message is about. Null if it does not say so.</summary>
    /// <remarks>Everybody else saw only <c>[...]</c> if the subject was encrypted. The real one is known as soon as the message was opened, and until the keys are locked.</remarks>
    string? SubjectOf(MessageSummary message);

    /// <summary>What the open conversation is about: the subject of the latest message, even if only an earlier one was opened. Null if it does not say so.</summary>
    string? Subject { get; }

    /// <summary>Reads again what could not be read, because the server answers again.</summary>
    Task RecoverAsync();

    /// <summary>Fetches a body again, this time with pictures from the Internet or as plain text.</summary>
    Task ReloadBodyAsync(Guid messageId, bool showRemote = false, bool asText = false);

    /// <summary>Signed and encrypted messages are read again when they are shown, because the keys have changed.</summary>
    void ForgetProtected();

    /// <summary>Senders whose pictures are always shown.</summary>
    Task<IReadOnlyList<string>> ListTrustedSendersAsync();

    Task DistrustSenderAsync(string address);

    Task DistrustAllAsync();

    /// <returns>Whether it worked.</returns>
    Task<bool> TrustSenderAsync(string address);

    /// <returns>Null if it cannot be read now.</returns>
    Task<MessageHeaders?> GetHeadersAsync(Guid messageId);

    /// <returns>Null if it cannot be read now, or is no text.</returns>
    Task<AttachmentText?> GetAttachmentTextAsync(Guid messageId, string partId);

    /// <returns>Null if it cannot be read now, or has no contacts.</returns>
    Task<AttachedContacts?> GetAttachedContactsAsync(Guid messageId, string partId);

    /// <returns>Null if it cannot be read now.</returns>
    Task<AttachedMessage?> GetAttachedMessageAsync(Guid messageId, string partId, bool showRemote);

    /// <summary>For a file cowlook does something with. Every other one goes from the server to the disk.</summary>
    LocalFile ToFile(Guid messageId, AttachmentSummary attachment);

    /// <summary>Answers a sender who wants a receipt. The message stops asking at once, and asks again if it did not work.</summary>
    /// <returns>Whether it worked.</returns>
    Task<bool> AnswerReceiptAsync(Guid messageId, ReceiptAnswer answer);

    /// <returns>Whether the sender's server has taken it.</returns>
    Task<bool> UnsubscribeAsync(Guid messageId);

    /// <summary>Shows pictures of this sender from now on, beginning with this message.</summary>
    Task TrustSenderAsync(MessageSummary message);

    /// <param name="messageId">Show this message of the conversation, and the others closed.</param>
    Task OpenAsync(MessageRow row, Guid? messageId = null);

    Task ToggleAsync(Guid messageId);

    Task RefreshAsync();

    void Close();
}
