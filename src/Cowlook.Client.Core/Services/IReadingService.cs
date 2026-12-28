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

    /// <summary>Whether a message shows its body. The latest and every unread one do so from the start.</summary>
    bool IsExpanded(Guid messageId);

    /// <summary>The body of a message that is open. Asking for it starts fetching it.</summary>
    OpenBody GetBody(Guid messageId);

    /// <summary>Fetches a body again, this time with pictures from the Internet or as plain text.</summary>
    Task ReloadBodyAsync(Guid messageId, bool showRemote = false, bool asText = false);

    /// <summary>Shows pictures of this sender from now on.</summary>
    /// <summary>Senders whose pictures are always shown.</summary>
    Task<IReadOnlyList<string>> ListTrustedSendersAsync();

    Task DistrustSenderAsync(string address);

    /// <returns>Whether the sender's server has taken it.</returns>
    Task<bool> UnsubscribeAsync(Guid messageId);

    Task TrustSenderAsync(MessageSummary message);

    Task OpenAsync(MessageRow row);

    Task ToggleAsync(Guid messageId);

    Task RefreshAsync();

    void Close();
}
