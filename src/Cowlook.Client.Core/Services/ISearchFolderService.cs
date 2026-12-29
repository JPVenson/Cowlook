namespace Cowlook.Client.Core.Services;

/// <summary>The numbers of unread messages beside the search folders.</summary>
public interface ISearchFolderService
{
    event Action? Changed;

    /// <summary>What cowlook knows without asking the mail server, so it can be less than what the search finds in the end. 0 until it is known.</summary>
    int CountUnread(Guid searchId);

    /// <summary>Counts if the searches or the messages have changed. Call it when the folders are shown.</summary>
    Task RefreshAsync();
}
