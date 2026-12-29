using Cowlook.Client.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Services;

internal sealed class BrowserNavigator(NavigationManager navigation) : INavigator
{
    // These pages are rendered by the server, so the browser has to load them.
    public void Leave(string address) => navigation.NavigateTo(address.TrimStart('/'), forceLoad: true, replace: true);

    public void Visit(string address) => navigation.NavigateTo(address, forceLoad: true);

    public void Reload() => navigation.Refresh(forceReload: true);
}
