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

    Task OpenAsync(MessageRow row);

    Task ToggleAsync(Guid messageId);

    Task RefreshAsync();

    void Close();
}
