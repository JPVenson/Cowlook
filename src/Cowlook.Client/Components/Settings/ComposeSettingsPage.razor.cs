using System.Globalization;
using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Signatures, sender addresses, and how sending behaves.</summary>
public sealed partial class ComposeSettingsPage : IDisposable
{
    private Signature? edited;
    private string signatureName = "", signatureHtml = "", newSender = "";
    private bool isAdding;
    private Editor? editor;
    private ElementReference nameInput;

    [Inject] private ISenderService Senders { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    public void Dispose() => Senders.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        Senders.Changed += Refresh;
        return Senders.LoadAsync();
    }

    private static Guid? Read(ChangeEventArgs args) => Guid.TryParse(args.Value as string, out var id) ? id : null;

    private void Edit(Signature? signature, bool isTemplate)
    {
        edited = signature ?? new(Guid.Empty, Senders.Options.Identities[0].AccountId, "", "", isTemplate);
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
        var isDone = await Senders.PutIdentityAsync(new(null, Senders.Options.Identities[0].AccountId, address));
        isAdding = false;
        return isDone;
    }

    private string Describe(string pattern) => pattern == "*" ? Text["AnyAddress"] : SenderPatterns.IsPattern(pattern) ? Text.Format("AnyAddressAt", SenderPatterns.DomainOf(pattern)) : pattern;

    private Task SetUndoSecondsAsync(ChangeEventArgs args) => Settings.SetUndoSecondsAsync(int.Parse((string)args.Value!, CultureInfo.InvariantCulture));

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
