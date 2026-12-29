using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Signatures, or texts to insert while writing: the list, and the editor for one of them.</summary>
public sealed partial class TextLibrary : IDisposable
{
    private Signature? edited;
    private string name = "", html = "";
    private bool hasTried, focusesName;
    private Editor? editor;
    private ElementReference nameField;

    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private ISenderService Senders { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [CascadingParameter] private SettingsGuard Guard { get; set; } = default!;
    [Parameter] public bool IsTemplate { get; set; }

    /// <summary>Only the texts of this mailbox. Without one they are those of all, and new ones belong to the own mailbox.</summary>
    [Parameter] public Guid? AccountId { get; set; }

    /// <summary>For the names of the commands.</summary>
    private string Kind => IsTemplate ? "template" : "signature";

    private IEnumerable<Signature> Texts => Senders.Options.Signatures.Where(text => text.IsTemplate == IsTemplate && (AccountId is null || text.AccountId == AccountId));

    public void Dispose()
    {
        Senders.Changed -= Refresh;
        Guard.IsDirty = false;
    }

    protected override void OnInitialized() => Senders.Changed += Refresh;

    protected override void OnParametersSet()
    {
        if (edited is not null && AccountId is { } account && account != edited.AccountId)
        {
            // Somebody has chosen another mailbox.
            Close();
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesName)
        {
            focusesName = false;
            await nameField.FocusAsync();
        }
    }

    private void Edit(Signature? text)
    {
        edited = text ?? new(Guid.Empty, AccountId ?? Accounts.Own?.Id ?? Guid.Empty, "", "", IsTemplate);
        (name, html, focusesName, hasTried) = (edited.Name, edited.Html, true, false);
    }

    private void Take(string changed)
    {
        html = changed;
        Note();
    }

    private void Note() => Guard.IsDirty = true;

    private void Close() => (edited, Guard.IsDirty) = (null, false);

    private async Task SaveAsync()
    {
        hasTried = true;
        var written = await editor!.ReadAsync();
        if (await Senders.PutSignatureAsync(new(edited!.Id == Guid.Empty ? null : edited.Id, edited.AccountId, name.Trim(), written, IsTemplate)))
        {
            Close();
        }
    }

    private async Task DeleteAsync(Signature text)
    {
        if (await Shell.ConfirmAsync(Text.Format("Library.deleteQuestion", text.Name), Text[IsTemplate ? "Library.deleteTemplate" : "Library.deleteSignature"], Text["Delete"]))
        {
            hasTried = true;
            await Senders.DeleteSignatureAsync(text.Id);
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
