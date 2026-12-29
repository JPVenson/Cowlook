using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Pages;

/// <summary>
/// A message being written in a window of its own (specs/ui-03, 3.3). It shows nothing but the form, and closes with it. The window the
/// message comes from tells how the sending went on. A link to a mail address, in a message or anywhere in the browser, opens here as well.
/// </summary>
public sealed partial class ComposePage : IAsyncDisposable
{
    private const string Path = "mail/compose/";

    private ScriptModule? module;
    private string? title;
    private bool isBegun;
    private Guid? opened;

    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public Guid? Id { get; set; }

    /// <summary>The <c>mailto:</c> link somebody has clicked.</summary>
    [SupplyParameterFromQuery(Name = "link")] private string? Link { get; set; }

    /// <summary>What another application on the device shares with cowlook, once it is installed. A page often comes with its address in the text.</summary>
    [SupplyParameterFromQuery(Name = "title")] private string? SharedTitle { get; set; }

    [SupplyParameterFromQuery(Name = "text")] private string? SharedText { get; set; }

    [SupplyParameterFromQuery(Name = "url")] private string? SharedUrl { get; set; }

    private ScriptModule Module => module ??= new(Script, "./Pages/ComposePage.razor.js");

    public static string AddressOf(Guid draftId) => $"{Path}{draftId}";

    /// <summary>For a browser that opens links to mail addresses here. It puts the link in place of the last two signs.</summary>
    public static string AddressForLinks(NavigationManager navigation) => $"{navigation.BaseUri}{Path}new?link=%s";

    /// <summary>Whether this window is there for one message only.</summary>
    public static bool IsShown(NavigationManager navigation) => navigation.ToBaseRelativePath(navigation.Uri).StartsWith(Path, StringComparison.Ordinal);

    public ValueTask DisposeAsync()
    {
        Compose.Changed -= Refresh;
        return module?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    protected override void OnInitialized() => Compose.Changed += Refresh;

    protected override Task OnParametersSetAsync()
    {
        if (Id is not { } id)
        {
            return BeginAsync();
        }

        // Drawn again after the message was sent or discarded it must not ask for it once more.
        var isKnown = opened == id || Compose.Active?.Id == id;
        opened = id;
        return isKnown ? Task.CompletedTask : Compose.OpenAsync(id);
    }

    /// <summary>Makes the draft and goes to its address, so that reloading the page does not make another one.</summary>
    private async Task BeginAsync()
    {
        if (isBegun)
        {
            // The frame around the page draws it again while the draft is on its way.
            return;
        }

        isBegun = true;
        var link = MailLink.Parse(Link);
        await Compose.OpenAsync(new DraftSeed("new", To: link?.To, Subject: link?.Subject ?? Cut(SharedTitle, 998), Text: link?.Text ?? Cut(string.Join('\n', new[] { SharedText, SharedUrl }.Where(part => !string.IsNullOrWhiteSpace(part))), 4000)));
        if (Compose.Active is { } session)
        {
            if (link is { Cc.Count: > 0 } or { Bcc.Count: > 0 })
            {
                Compose.Edit(session, content => content with { Cc = link.Cc, Bcc = link.Bcc });
            }

            Navigation.NavigateTo(AddressOf(session.Id), replace: true);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // The list of windows of the computer shows what each of them is about.
        var current = Compose.Active is { Subject.Length: > 0 } session ? session.Subject : Text["New"];
        if (current != title)
        {
            title = current;
            await Module.RunAsync("name", $"{current} - {Session.Ui.ProductName}");
        }
    }

    private static string? Cut(string? text, int length) => string.IsNullOrWhiteSpace(text) ? null : text.Length <= length ? text : text[..length];

    private async Task LeaveAsync()
    {
        // Only a window that was opened by a page can be closed by one. In any other the person goes on with their mail.
        if (!await Module.GetAsync("close", false))
        {
            Navigation.NavigateTo("mail");
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
