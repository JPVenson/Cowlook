using Cowlook.Client.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Services;

internal sealed class BrowserNavigator(NavigationManager navigation) : INavigator
{
    // The login page is rendered by the server, so the browser has to load it.
    public void OpenLogin() => navigation.NavigateTo(Contracts.Routes.Login, forceLoad: true, replace: true);

    public void Reload() => navigation.Refresh(forceReload: true);
}
