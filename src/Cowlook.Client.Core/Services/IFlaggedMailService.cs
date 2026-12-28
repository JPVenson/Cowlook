using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The flagged messages of all folders, which the to-do list shows beside its tasks. A flag is removed like a task is done.</summary>
public interface IFlaggedMailService
{
    event Action? Changed;

    /// <summary>The to-do page shows them. It is remembered while somebody reads one of them in mail.</summary>
    bool IsShown { get; set; }

    /// <summary>The latest first.</summary>
    IReadOnlyList<MessageSummary> Messages { get; }

    /// <summary>Those whose flag was removed here since the page was opened, so that a slip can be taken back.</summary>
    IReadOnlyList<MessageSummary> Done { get; }

    /// <summary>All of them, also those that have not been read yet.</summary>
    int Total { get; }

    bool HasMore { get; }
    bool IsLoaded { get; }
    bool HasReadError { get; }

    /// <summary>The last change of a flag was not stored.</summary>
    bool HasWriteError { get; }

    /// <summary>Begins to follow changes. Call it when the page appears.</summary>
    Task OpenAsync();

    void Leave();

    Task RefreshAsync();

    Task ReadMoreAsync();

    Task SetFlaggedAsync(MessageSummary message, bool isFlagged);

    void ForgetError();
}
