namespace Cowlook.Client.Core.Services;

/// <summary>Start and end of the application in this tab.</summary>
public interface ISessionService
{
    string DisplayName { get; }
    string MailboxAddress { get; }

    /// <summary>Whether the first screen can be shown.</summary>
    bool IsReady { get; }
    bool HasLoadError { get; }
    bool HasSignOutError { get; }

    /// <summary>Loads everything for the first screen. Call it again after an error.</summary>
    Task LoadAsync();

    Task SignOutAsync();
}
