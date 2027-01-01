using System.Globalization;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Pages;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Settings;

/// <summary>Signatures, sender addresses, and how sending behaves.</summary>
public sealed partial class ComposeSettingsPage : IAsyncDisposable
{
    private static readonly (string Value, string Label)[] Fonts = [("sans", "FontSans"), ("serif", "FontSerif"), ("mono", "FontMono")];
    private static readonly int[] FontSizes = [9, 10, 11, 12, 14, 16, 18];
    private string newSender = "";
    private bool isAdding, canTakeLinks, hasAsked, takesFromSogo;
    private ScriptModule? module;

    /// <summary>What came of asking the mail server about a sender once more.</summary>
    private (string Address, string Text)? answer;

    /// <summary>Senders and signatures belong to one mailbox.</summary>
    private Guid account;

    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private ISenderService Senders { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    public ValueTask DisposeAsync()
    {
        Senders.Changed -= Refresh;
        Settings.Changed -= Refresh;
        return module?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    protected override Task OnInitializedAsync()
    {
        Senders.Changed += Refresh;
        Settings.Changed += Refresh;
        account = Mail.Folder?.AccountId ?? Accounts.Own?.Id ?? Guid.Empty;
        return Senders.LoadAsync();
    }

    private async Task CheckAsync(Identity identity)
    {
        (isAdding, answer) = (true, null);
        if (SenderPatterns.IsPattern(identity.Address))
        {
            // Nobody can ask for a whole pattern, but to store it once more asks about one of its addresses.
            await PutAsync(identity);
        }
        else if (await Senders.CheckAsync(identity.AccountId, identity.Address, isAgain: true) is { Verdict: not "allowed" } verdict)
        {
            answer = (identity.Address, verdict.Detail ?? Text["Sender.noAnswer"]);
        }

        await Senders.ReloadAsync();
        isAdding = false;
    }

    private async Task DeleteSenderAsync(Guid id, string address)
    {
        if (await Shell.ConfirmAsync(Text.Format("Library.deleteQuestion", address), Text["SenderDeleteHint"], Text["Delete"]))
        {
            await Senders.DeleteIdentityAsync(id);
        }
    }

    private IReadOnlyList<Identity> Identities => [.. Senders.Options.Identities.Where(identity => identity.AccountId == account)];

    private IReadOnlyList<Signature> Signatures => [.. Senders.Options.Signatures.Where(signature => !signature.IsTemplate && signature.AccountId == account)];

    private IReadOnlyList<SenderGrant> Grants => [.. Senders.Options.Grants.Where(grant => grant.AccountId == account)];

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            module = new(Script, "./Components/Settings/ComposeSettingsPage.razor.js");
            canTakeLinks = await module.GetAsync("canTakeLinks", false);
            StateHasChanged();
        }
    }

    /// <summary>The browser asks, and nobody learns the answer.</summary>
    private async Task TakeLinksAsync() => hasAsked = await module!.RunAsync("takeLinks", ComposePage.AddressForLinks(Navigation));

    private static Guid? Read(ChangeEventArgs args) => Guid.TryParse(args.Value as string, out var id) ? id : null;

    private Signature? FindDefault(bool isReply) => Senders.Options.FindDefault(account, isReply, Settings.Signatures);

    private string DescribeDefault(bool isReply) => Text.Format("AccountSignature", FindDefault(isReply)?.Name ?? Text["NoSignature"]);

    private Task SetDefaultAsync(Guid? id, bool isReply)
    {
        // What is stored may name a signature that is gone. It ends here.
        var chosen = id == Signature.None ? null : id;
        return Settings.SetSignaturesAsync(new(account, isReply ? FindDefault(isReply: false)?.Id : chosen, isReply ? chosen : FindDefault(isReply: true)?.Id));
    }

    private Task<bool> PutAsync(Identity identity) => Senders.PutIdentityAsync(new(
        identity.Id == identity.AccountId ? null : identity.Id, identity.AccountId, identity.Address, identity.DisplayName, identity.ReplyTo, identity.IsDefault, identity.SignatureForNew, identity.SignatureForReply,
        identity.SentFolder, identity.IsHidden));

    private async Task AddSenderAsync()
    {
        if (await AddAsync(newSender.Trim()))
        {
            newSender = "";
        }
    }

    private async Task<bool> AddAsync(string address)
    {
        isAdding = true;
        var isDone = await Senders.PutIdentityAsync(new(null, account, address));
        isAdding = false;
        return isDone;
    }

    private string Describe(string pattern) => pattern == "*" ? Text["AnyAddress"] : SenderPatterns.IsPattern(pattern) ? Text.Format("AnyAddressAt", SenderPatterns.DomainOf(pattern)) : pattern;

    private Task SetUndoSecondsAsync(ChangeEventArgs args) => Settings.SetUndoSecondsAsync(int.Parse((string)args.Value!, CultureInfo.InvariantCulture));

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
