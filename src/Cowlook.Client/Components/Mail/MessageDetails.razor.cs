using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Mail;

/// <summary>Where a message comes from: what the mail server has found out, and the header as it is.</summary>
public sealed partial class MessageDetails : IAsyncDisposable
{
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public MessageDetail Message { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }

    private MessageHeaders? headers;
    private bool hasFailed, isCopied;
    private ElementReference close;
    private ScriptModule? module;

    private IEnumerable<(string Label, string Value)> Facts => new (string Label, string? Value)[]
    {
        (Text["From"], Message.Summary.From is { } from ? People([from]) : null),
        (Text["SentBy"], Message.Sender is { } sender ? People([sender]) : null),
        (Text["ReplyAddress"], People(Message.ReplyTo)),
        (Text["To"], People(Message.To)),
        (Text["Cc"], People(Message.Cc)),
        (Text["Bcc"], People(Message.Bcc)),
        (Text["SentAt"], Message.Summary.SentAt is { } sent ? sent.ToLocalTime().ToString("F", Text.Culture) : null),
        (Text["ReceivedAt"], Message.Summary.ReceivedAt.ToLocalTime().ToString("F", Text.Culture)),
        (Text["Folder"], Mail.Folders.FirstOrDefault(folder => folder.Id == Message.Summary.FolderId) is { } folder ? Text.FolderName(folder) : null),
        (Text["SortSize"], Text.Size(Message.Summary.Size)),
        (Text["MessageNumber"], Message.InternetMessageId)
    }.Where(fact => !string.IsNullOrEmpty(fact.Value)).Select(fact => (fact.Label, fact.Value!));

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    protected override async Task OnInitializedAsync()
    {
        headers = await Reading.GetHeadersAsync(Message.Summary.Id);
        hasFailed = headers is null;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await close.FocusAsync();
        }
    }

    private static string People(IReadOnlyList<MailAddress> people) => string.Join("; ", people.Select(person => person.Name is null ? person.Address : $"{person.Name} <{person.Address}>"));

    private async Task CopyAsync()
    {
        module ??= new(Script, "./Components/Mail/MessageCard.razor.js");
        isCopied = await module.RunAsync("copy", headers!.Text);
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
