using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What the server knows about notices for this browser while no tab is open. The browser itself has to agree as well.</summary>
public interface INoticeService
{
    /// <summary>Null as long as nobody has asked, or without an answer.</summary>
    NoticeTargetResponse? Current { get; }

    Task LoadAsync();

    /// <returns>Whether the server has taken it.</returns>
    Task<bool> SetAsync(NoticeTargetRequest request);

    Task RemoveAsync();

    /// <summary>Has an example sent to this browser.</summary>
    /// <returns>Whether its push service has taken it.</returns>
    Task<bool> TryAsync();
}
