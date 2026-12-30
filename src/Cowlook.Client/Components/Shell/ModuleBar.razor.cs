using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Cowlook.Client.Components.Shell;

/// <summary>The parts of the application: at the left, and at the bottom of a phone.</summary>
public sealed partial class ModuleBar : IDisposable
{
    /// <summary>Address, resource key and icon. A new part needs an entry here and a page with the route.</summary>
    private static readonly (string Path, string Label, string Icon)[] Modules =
        [("mail", "Mail", "mail"), ("calendar", "Calendar", "calendar"), ("people", "People", "people"), ("tasks", "Tasks", "tasks")];

    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    public static bool IsMail(NavigationManager navigation) => PathOf(navigation) is "" or "mail";

    /// <summary>The chapter of the guide about what is open.</summary>
    public static string HelpChapterOf(NavigationManager navigation) => PathOf(navigation) switch { "calendar" or "tasks" => "calendar", "people" => "people", _ => "mail" };

    public void Dispose() => Navigation.LocationChanged -= Refresh;

    protected override void OnInitialized() => Navigation.LocationChanged += Refresh;

    private static string PathOf(NavigationManager navigation) => navigation.ToBaseRelativePath(navigation.Uri).Split('/', '?', '#')[0];

    private bool IsOpen(string path) => path == "mail" ? IsMail(Navigation) : PathOf(Navigation) == path;

    private void Refresh(object? sender, LocationChangedEventArgs args) => _ = InvokeAsync(StateHasChanged);
}
