namespace Cowlook.Client.Core.Services;

/// <summary>What the logic needs from the browser's address bar.</summary>
public interface INavigator
{
    /// <summary>Leaves the application for a page of the server, for example the one that says goodbye.</summary>
    /// <param name="address">Below the root of cowlook.</param>
    void Leave(string address);

    /// <summary>Leaves the application for a page of somebody else that this server has named. From there the browser comes back.</summary>
    void Visit(string address);

    /// <summary>Starts the application again.</summary>
    void Reload();
}
