namespace Cowlook.Client.Core.Services;

/// <summary>What the logic needs from the browser's address bar.</summary>
public interface INavigator
{
    /// <summary>Leaves the application for the login page.</summary>
    void OpenLogin();

    /// <summary>Starts the application again.</summary>
    void Reload();
}
