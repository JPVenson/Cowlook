using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>A message that is attached to another one. It can be read, and its files are there; everything else needs a message of one's own.</summary>
public sealed partial class AttachedMessageViewer
{
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>The message on the screen, not the attached one.</summary>
    [Parameter, EditorRequired] public Guid MessageId { get; set; }
    [Parameter, EditorRequired] public AttachmentSummary File { get; set; } = default!;
    [Parameter, EditorRequired] public Func<AttachmentSummary, string> AddressOf { get; set; } = default!;

    /// <summary>Somebody opens a file of this message. It takes the place of the message until it is closed.</summary>
    [Parameter] public EventCallback<AttachmentSummary> FileOpened { get; set; }
    [Parameter] public EventCallback<AttachmentSummary> ContactsWanted { get; set; }
    [Parameter] public EventCallback<AttachmentSummary> EventsWanted { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private AttachedMessage? message;
    private bool hasFailed;
    private ElementReference close;

    private string Title => message?.Subject ?? File.Name;

    private IReadOnlyList<AttachmentSummary> Files => [.. message?.Attachments.Where(attachment => !attachment.IsInline) ?? []];

    protected override Task OnInitializedAsync() => LoadAsync(showRemote: false);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await close.FocusAsync();
        }
    }

    private async Task LoadAsync(bool showRemote)
    {
        var answer = await Reading.GetAttachedMessageAsync(MessageId, File.PartId, showRemote);
        (message, hasFailed) = (answer ?? message, answer is null);
    }

    private IEnumerable<(string Label, string Value)> Lines(AttachedMessage shown) => new[]
    {
        (Text["From"], shown.From is { } from ? Name(from) : ""), (Text["To"], Names(shown.To)), (Text["Cc"], Names(shown.Cc)),
        (Text["SortDate"], shown.SentAt?.ToLocalTime().ToString("f", Text.Culture) ?? "")
    }.Where(line => line.Item2.Length > 0);

    private static string Names(IReadOnlyList<MailAddress> people) => string.Join("; ", people.Select(Name));

    private static string Name(MailAddress person) => person.Name is null ? person.Address : $"{person.Name} <{person.Address}>";

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
