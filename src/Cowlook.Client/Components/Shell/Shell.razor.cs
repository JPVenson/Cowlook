using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Pages;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Shell;

/// <summary>
/// The frame around every page. It stays while somebody goes from one part of the application to another, so the connection to
/// the server and everything the services hold stay as well. A page fills the sections <c>search</c> and <c>overlay</c>. A window for
/// writing one message has nothing around it.
/// </summary>
public sealed partial class Shell : IAsyncDisposable
{
    private readonly ShellContext context;
    private bool showsSettings, showsHelp, showsGuide;
    private Question? question;
    private (FolderQuestion Asked, TaskCompletionSource<FolderAnswer?> Answer)? folderQuestion;
    private int? shownUnread;
    private DotNetObjectReference<Shell>? reference;
    private ScriptModule? module;
    private string? settingsPage;
    private RuleEntry? newRule;
    private bool focusesSettingsButton, focusesGuideButton, watchesKeys, showsAgenda, focusesAgenda;
    private ElementReference settingsButton, guideButton, agendaButton, workspace;

    public Shell() => context = new(OpenSettings, ConfirmAsync, ChooseFolderAsync, SignOutAsync, Refresh);

    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private IFilterService Filters { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ILiveService Live { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private IOutboxService Outbox { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;
    [Inject] private IPhotoService Photos { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private BrowserNotices Notices { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;

    private MailText Text { get; set; } = new("auto", fallback: "en");

    public async ValueTask DisposeAsync()
    {
        Settings.Changed -= Refresh;
        Live.ConnectionChanged -= Refresh;
        Live.NewMail -= Notify;
        Mail.Changed -= ShowUnread;
        reference?.Dispose();
        if (module is not null)
        {
            await module.DisposeAsync();
        }
    }

    /// <summary>Somebody has clicked a notification of the browser.</summary>
    [JSInvokable]
    public async Task OpenNotifiedAsync(Guid messageId)
    {
        if (await Mail.FindMessagesAsync([messageId]) is not [var message])
        {
            return;
        }

        if (context.OpenMessage is { } open)
        {
            await open(message);
            return;
        }

        context.WantedMessage = message;
        Navigation.NavigateTo("mail");
    }

    /// <summary>The same for one that came while no tab was open, or for the address it has opened.</summary>
    [JSInvokable]
    public Task OpenNoticeAsync(string url)
    {
        const string message = "/mail?open=";
        if (url.StartsWith(message, StringComparison.Ordinal))
        {
            return Guid.TryParse(url[message.Length..], out var id) ? OpenNotifiedAsync(id) : Task.CompletedTask;
        }

        Navigation.NavigateTo(url.TrimStart('/'));
        return Task.CompletedTask;
    }

    /// <summary>Asks the servers for news at once.</summary>
    [JSInvokable]
    public Task SynchroniseAsync() => Task.WhenAll(Mail.SynchroniseAsync(), context.Synchronise?.Invoke() ?? Task.CompletedTask);

    [JSInvokable]
    public Task UndoAsync() => Mail.CanUndo ? Mail.UndoAsync() : Task.CompletedTask;

    protected override Task OnInitializedAsync()
    {
        Settings.Changed += Refresh;
        Live.ConnectionChanged += Refresh;
        Live.NewMail += Notify;
        Mail.Changed += ShowUnread;
        return LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesSettingsButton)
        {
            focusesSettingsButton = false;
            await settingsButton.FocusAsync();
        }

        if (focusesGuideButton)
        {
            focusesGuideButton = false;
            await guideButton.FocusAsync();
        }

        if (!watchesKeys && Session.IsReady)
        {
            watchesKeys = true;
            await Module.RunAsync("watchKeys", workspace, Reference);
            await Module.RunAsync("followNotices", Reference);
            await using var files = new ScriptModule(Script, FileDrop.ScriptPath);
            await files.RunAsync("guard");
        }
    }

    private async Task LoadAsync()
    {
        await Session.LoadAsync();
        DisplayZone.Use(Settings);
        FollowSettings();
        if (Session.IsReady)
        {
            // For as long as the tab is open. It ends together with the session.
            _ = Live.RunAsync();
            await Outbox.LoadAsync();
            await Categories.LoadAsync();
            _ = Photos.LoadAsync();
            showsAgenda = Settings.ShowsAgenda && await HasRoomForAgendaAsync();
            if (Settings.StartPage != "mail" && Navigation.ToAbsoluteUri(Navigation.Uri).PathAndQuery == new Uri(Navigation.BaseUri).AbsolutePath)
            {
                // Only for the bare address. A link to somewhere, or the way back from a sign-in, leads where it says.
                Navigation.NavigateTo(Settings.StartPage, replace: true);
            }

            TakeLinkResult();
            await TakeNoticeAsync();
            _ = Notices.RenewAsync(Session.PersonId!.Value, Text.Language);
        }
    }

    /// <summary>A click on a notice has opened this tab.</summary>
    private Task TakeNoticeAsync()
    {
        var address = Navigation.ToAbsoluteUri(Navigation.Uri);
        if (!address.Query.StartsWith("?open=", StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        Navigation.NavigateTo("mail", replace: true);
        return OpenNoticeAsync(address.PathAndQuery);
    }

    /// <summary>Somebody comes back from a provider that was asked for a mailbox. The settings say what came of it, and the address forgets it.</summary>
    private void TakeLinkResult()
    {
        const string name = $"?{AccountLinkResults.Parameter}=";
        if (Navigation.ToAbsoluteUri(Navigation.Uri).Query is { } query && query.StartsWith(name, StringComparison.Ordinal))
        {
            Accounts.LinkResult = Uri.UnescapeDataString(query[name.Length..]);
            Navigation.NavigateTo("mail", replace: true);
            OpenSettings("account", null);
        }
    }

    private void Refresh() => _ = InvokeAsync(() =>
    {
        FollowSettings();
        StateHasChanged();
    });

    private void FollowSettings()
    {
        // The same object as long as nothing changes, because everything below renders anew for another one.
        var fallback = Session.Ui.Cultures?[0] ?? "en";
        Text = Text.IsFor(Settings.Language, fallback, Settings.TimeFormat, Settings.DateFormat) ? Text : new(Settings.Language, fallback, Settings.TimeFormat, Settings.DateFormat);
    }

    /// <summary>With less room the pane lies over the message, which nobody wants to find there the next time.</summary>
    private Task<bool> HasRoomForAgendaAsync() => Module.GetAsync("isRoomy", false);

    private async Task ShowAgendaAsync(bool isShown)
    {
        showsAgenda = focusesAgenda = isShown;
        if (!isShown)
        {
            await agendaButton.FocusAsync();
        }

        if (await HasRoomForAgendaAsync())
        {
            await Settings.SetShowsAgendaAsync(isShown);
        }
    }

    private DotNetObjectReference<Shell> Reference => reference ??= DotNetObjectReference.Create(this);

    private ScriptModule Module => module ??= new(Script, "./Components/Shell/Shell.razor.js");

    private Task HandleKeyAsync(KeyboardEventArgs args)
    {
        if (args.Key == "?" && Settings.Shortcuts && !args.CtrlKey && !args.AltKey && !args.MetaKey)
        {
            showsHelp = true;
            return Task.CompletedTask;
        }

        // A program that types what somebody says would otherwise delete and archive with every word.
        var isSingle = args is { Key.Length: 1, CtrlKey: false, MetaKey: false, AltKey: false } && args.Key != " ";
        return isSingle && !Settings.Shortcuts ? Task.CompletedTask
            : context.Shortcut?.Invoke(Settings.HasGmailKeys && ModuleBar.IsMail(Navigation) ? GmailKeys.Translate(args) : args) ?? Task.CompletedTask;
    }

    /// <summary>The number of unread messages of the inbox, where people look when cowlook is one of many tabs.</summary>
    private void ShowUnread()
    {
        var unread = Mail.Folders.Where(folder => folder.Role == "inbox").Sum(folder => folder.Unread);
        if (unread != shownUnread && !ComposePage.IsShown(Navigation))
        {
            shownUnread = unread;
            _ = Module.RunAsync("showUnread", unread, Session.Ui.ProductName);
        }
    }

    private void Notify(IReadOnlyList<Guid> ids) => _ = InvokeAsync(async () =>
    {
        if (!Settings.DesktopNotifications || ComposePage.IsShown(Navigation) || !await Module.GetAsync("isAway", false))
        {
            return;
        }

        foreach (var message in (await Mail.FindMessagesAsync(ids)).Take(3))
        {
            await Module.RunAsync("notify", message.From?.Name ?? message.From?.Address ?? Text["UnknownSender"], message.Subject ?? Text["NoSubject"], message.Id, Reference);
        }
    });

    private Task<bool> ConfirmAsync(string title, string? message, string confirmLabel)
    {
        question?.Answer.TrySetResult(false);
        question = new(title, message, confirmLabel, new());
        Refresh();
        return question.Answer.Task;
    }

    /// <summary>
    /// Messages leave without a session as well, for a day at most (D-105). Whoever signs out should know. The seconds in which sending
    /// can be undone cause no question.
    /// </summary>
    private async Task SignOutAsync(bool everywhere)
    {
        var soon = Clock.GetUtcNow().AddSeconds(35);
        var waiting = Outbox.Open.Count(item => item.State == "waiting" || (everywhere && item.State == "scheduled" && item.NotBefore > soon));
        if (waiting == 0 || await ConfirmAsync(waiting == 1 ? Text["SignOutWaitingOne"] : Text.Format("SignOutWaiting", waiting), Text["SignOutWaitingHint"], Text["SignOut"]))
        {
            await Session.SignOutAsync(everywhere);
        }
    }

    private Task<FolderAnswer?> ChooseFolderAsync(FolderQuestion asked)
    {
        folderQuestion?.Answer.TrySetResult(null);
        folderQuestion = (asked, new());
        Refresh();
        return folderQuestion.Value.Answer.Task;
    }

    private void AnswerFolder(FolderAnswer? answer)
    {
        var answered = folderQuestion;
        folderQuestion = null;
        answered?.Answer.TrySetResult(answer);
    }

    private IReadOnlyList<FolderSummary> FoldersFor(FolderQuestion asked)
    {
        var excluded = asked.Excluded.ToHashSet();
        for (var count = -1; count != excluded.Count;)
        {
            count = excluded.Count;
            excluded.UnionWith(Mail.Folders.Where(folder => folder.ParentId is { } parent && excluded.Contains(parent)).Select(folder => folder.Id));
        }

        return [.. Mail.Folders.Where(folder => !excluded.Contains(folder.Id) && (asked.AccountId is null || folder.AccountId == asked.AccountId)
                && (asked.FirstAccountId is null || folder.AccountId == asked.FirstAccountId || folder.Role != "drafts"))
            .OrderBy(folder => asked.FirstAccountId is { } first && folder.AccountId != first)];
    }

    private void Answer(bool isYes)
    {
        var answered = question;
        question = null;
        answered?.Answer.TrySetResult(isYes);
    }

    private void OpenSettings(string? page, RuleEntry? rule)
    {
        (showsSettings, settingsPage, newRule) = (true, page, rule);
        StateHasChanged();
    }

    private void CloseGuide() => (showsGuide, focusesGuideButton) = (false, true);

    private void OpenSettingsFromGuide(string page)
    {
        showsGuide = false;
        OpenSettings(page, null);
    }

    private void CloseSettings()
    {
        (showsSettings, focusesSettingsButton) = (false, true);

        // What stands above the inbox is about the own mailbox again.
        if (Accounts.Own is { } own && Filters.AccountId != own.Id)
        {
            Filters.SelectAccount(own.Id);
            _ = Filters.WatchAsync();
        }
    }

    private async Task OpenDraftAsync(Guid draftId)
    {
        if (!ModuleBar.IsMail(Navigation))
        {
            Navigation.NavigateTo("mail");
        }

        await Compose.ParkAsync();
        await Compose.OpenAsync(draftId);
    }

    private sealed record Question(string Title, string? Message, string ConfirmLabel, TaskCompletionSource<bool> Answer);
}
