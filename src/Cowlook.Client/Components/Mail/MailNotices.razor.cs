using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Mail;

/// <summary>Tells about mail that has just come into the inbox, wherever somebody is in cowlook (specs/ui-02, section 10.1).</summary>
public sealed partial class MailNotices : IAsyncDisposable
{
    public const string ScriptPath = "./Components/Mail/MailNotices.razor.js";
    private const int Most = 3;
    private const int Seconds = 10;

    private readonly List<(MessageSummary Message, int SecondsLeft)> shown = [];
    private int many, secondsOfMany;
    private ElementReference area;
    private DotNetObjectReference<MailNotices>? reference;
    private ScriptModule? module;

    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ILiveService Live { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Somebody wants to read this one.</summary>
    [Parameter] public EventCallback<Guid> Opened { get; set; }

    public async ValueTask DisposeAsync()
    {
        Live.NewMail -= Show;
        if (module is not null)
        {
            await module.DisposeAsync();
        }

        reference?.Dispose();
    }

    /// <summary>A second in which somebody could have read them. The script leaves out those in which nobody looked, or was about to click.</summary>
    [JSInvokable]
    public void Tick()
    {
        var isOver = many > 0 && --secondsOfMany <= 0;
        many = isOver ? 0 : many;
        for (var index = shown.Count - 1; index >= 0; index--)
        {
            shown[index] = shown[index] with { SecondsLeft = shown[index].SecondsLeft - 1 };
        }

        if (shown.RemoveAll(entry => entry.SecondsLeft <= 0) > 0 || isOver)
        {
            StateHasChanged();
        }
    }

    protected override void OnInitialized() => Live.NewMail += Show;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            reference = DotNetObjectReference.Create(this);
            module = new(Script, ScriptPath);
            await module.RunAsync("countSeconds", area, reference);
        }
    }

    private void Show(IReadOnlyList<Guid> ids) => _ = InvokeAsync(async () =>
    {
        var arrived = (await Mail.FindMessagesAsync(ids)).Where(message => message.IsUnread && IsInInbox(message)).OrderBy(message => message.ReceivedAt).ToList();
        if (arrived.Count > 0 && Settings.NoticeSound)
        {
            await module!.RunAsync("play");
        }

        if (arrived.Count == 0 || !Settings.MailNotices || await IsInSightAsync(arrived[0]))
        {
            return;
        }

        if (many > 0 || shown.Count + arrived.Count > Most)
        {
            (many, secondsOfMany) = (many + shown.Count + arrived.Count, Seconds);
            shown.Clear();
        }
        else
        {
            shown.AddRange(arrived.Select(message => (message, Seconds)));
        }

        StateHasChanged();
    });

    private bool IsInInbox(MessageSummary message) => Mail.Folders.FirstOrDefault(folder => folder.Id == message.FolderId)?.Role == "inbox";

    /// <summary>Whoever looks at the beginning of the inbox sees it appear there.</summary>
    private async Task<bool> IsInSightAsync(MessageSummary message) =>
        ModuleBar.IsMail(Navigation) && Mail.Folder?.Id == message.FolderId && Mail.View is { IsPlain: true, SortBy: "receivedAt", IsDescending: true }
        && await module!.GetAsync("isListAtStart", false);

    private Task OpenAsync(MessageSummary message)
    {
        Remove(message);
        return Opened.InvokeAsync(message.Id);
    }

    private async Task OpenInboxAsync()
    {
        Clear();
        if (Mail.Folders.FirstOrDefault(folder => folder.Role == "inbox") is { } inbox)
        {
            Reading.Close();
            Navigation.NavigateTo("mail");
            await Mail.ShowAsync(Settings.ViewOf(inbox.Id), inbox.Id);
        }
    }

    private Task ActAsync(MessageSummary message, MessageAction action)
    {
        Remove(message);
        return Mail.ApplyToMessagesAsync([message], action);
    }

    private void Remove(MessageSummary message) => shown.RemoveAll(entry => entry.Message.Id == message.Id);

    private void Clear() => many = 0;
}
