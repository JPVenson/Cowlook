using System.Globalization;
using Cowlook.Client.Components.Common;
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
    private Signature? edited;
    private string signatureName = "", signatureHtml = "", newSender = "";
    private bool isAdding, canTakeLinks, hasAsked;
    private ScriptModule? module;
    private Editor? editor;
    private ElementReference nameInput;

    /// <summary>Senders and signatures belong to one mailbox.</summary>
    private Guid account;

    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private ISenderService Senders { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    public ValueTask DisposeAsync()
    {
        Senders.Changed -= Refresh;
        return module?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    protected override Task OnInitializedAsync()
    {
        Senders.Changed += Refresh;
        account = Mail.Folder?.AccountId ?? Accounts.Own?.Id ?? Guid.Empty;
        return Senders.LoadAsync();
    }

    private IReadOnlyList<Identity> Identities => [.. Senders.Options.Identities.Where(identity => identity.AccountId == account)];

    private IReadOnlyList<Signature> Signatures => [.. Senders.Options.Signatures.Where(signature => signature.AccountId == account)];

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

    private void Edit(Signature? signature, bool isTemplate)
    {
        edited = signature ?? new(Guid.Empty, account, "", "", isTemplate);
        (signatureName, signatureHtml) = (edited.Name, edited.Html);
    }

    private async Task SaveSignatureAsync()
    {
        var html = await editor!.ReadAsync();
        if (await Senders.PutSignatureAsync(new(edited!.Id == Guid.Empty ? null : edited.Id, edited.AccountId, signatureName.Trim(), html, edited.IsTemplate)))
        {
            edited = null;
        }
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
