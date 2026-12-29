using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>From whom a message comes: chosen from the list or typed, and checked by the mail server (specs/ui-03, section 5).</summary>
public sealed partial class SenderField
{
    private string? typed;
    private bool isOpen;
    private int highlighted;
    private ElementReference input;

    [Inject] private ISenderService Senders { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public ComposeSession Session { get; set; } = default!;

    /// <summary>The person has decided about the sender, so the signature may follow.</summary>
    [Parameter] public EventCallback SenderChanged { get; set; }

    private MailAddress? Default => Senders.Options.Identities.FirstOrDefault(identity => identity.IsDefault && identity.AccountId == Session.AccountId) is { } identity ? new(identity.DisplayName, identity.Address) : null;

    /// <summary>The same address without the tag behind its plus sign, which some servers refuse.</summary>
    private MailAddress WithoutTag => new(Session.From.Name, Session.From.Address[..Session.From.Address.IndexOf('+', StringComparison.Ordinal)] + Session.From.Address[Session.From.Address.LastIndexOf('@')..]);

    /// <summary>The name of an identity comes from the settings. With any other address recipients see what stands here.</summary>
    private bool HasFreeName => Senders.Find(Session.From.Address, Session.AccountId) is null or { Origin: "remembered" or "listed" };

    private IReadOnlyList<MailAddress> Rows => SenderSuggestions.Create(typed ?? "", Senders.Options);

    /// <summary>Takes over what is typed but not finished, so that nothing leaves from another address than the one shown.</summary>
    public Task CommitAsync() => typed is null ? Task.CompletedTask : Rows is [var first, ..] ? TakeAsync(Rows[Math.Clamp(highlighted, 0, Rows.Count - 1)] ?? first) : Task.CompletedTask;

    private void Open() => isOpen = true;

    private void Type(ChangeEventArgs args)
    {
        typed = args.Value as string;
        (isOpen, highlighted) = (true, 0);
    }

    private async Task HandleKeyAsync(KeyboardEventArgs args)
    {
        switch (args.Key)
        {
            case "ArrowDown" or "ArrowUp" when !isOpen:
                isOpen = true;
                break;
            case "ArrowDown" when Rows.Count > 0:
                highlighted = (highlighted + 1) % Rows.Count;
                typed ??= "";
                break;
            case "ArrowUp" when Rows.Count > 0:
                highlighted = highlighted <= 0 ? Rows.Count - 1 : highlighted - 1;
                typed ??= "";
                break;
            case "Enter" when typed is not null && Rows.Count > 0:
                await TakeAsync(Rows[Math.Min(highlighted, Rows.Count - 1)]);
                break;
            case "Escape":
                (typed, isOpen) = (null, false);
                break;
        }
    }

    private async Task TakeAsync(MailAddress sender)
    {
        (typed, isOpen, highlighted) = (null, false, 0);
        await Compose.SetSenderAsync(Session, sender);
        await SenderChanged.InvokeAsync();
    }

    private async Task LeaveAsync()
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            typed = null;
        }

        await CommitAsync();
        isOpen = false;
    }

    private void SetName(ChangeEventArgs args) =>
        Compose.Edit(Session, content => content with { From = content.From with { Name = string.IsNullOrWhiteSpace(args.Value as string) ? null : ((string)args.Value!).Trim() } });
}
