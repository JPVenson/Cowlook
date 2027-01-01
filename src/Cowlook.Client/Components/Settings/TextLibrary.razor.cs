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

    /// <summary>Names of the pictures on their way. The text can be saved when they are in it.</summary>
    private readonly Dictionary<int, string> uploads = [];
    private string? refusal;
    private Editor? editor;
    private ElementReference nameField;

    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private ISenderService Senders { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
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
        refusal = null;
        uploads.Clear();
    }

    private void Take(string changed)
    {
        html = changed;
        Note();
    }

    private void Note() => Guard.IsDirty = true;

    private async Task AddPicturesAsync(IReadOnlyList<PickedFile> files)
    {
        refusal = null;
        foreach (var file in files)
        {
            if (file is { IsInline: true, Size: <= SignatureRequest.MaxPictureBytes })
            {
                uploads[file.Key] = file.Name;
                await editor!.UploadAsync(file.Key, Senders.GetPictureTarget(file.Name));
                continue;
            }

            refusal = file.IsInline ? Text.Format("PictureTooLarge", file.Name, Text.Size(SignatureRequest.MaxPictureBytes)) : Text.Format("OnlyPictures", file.Name);
            await editor!.ForgetFileAsync(file.Key);
        }
    }

    private void EndPicture(int key, DraftAttachment? picture, string? problem)
    {
        uploads.Remove(key, out var file);
        if (picture is { Url: { } address })
        {
            _ = editor!.InsertPictureAsync(address, picture.Name);
            Note();
        }
        else if (file is not null)
        {
            refusal = Text.Format("PictureFailed", file);
        }

        StateHasChanged();
    }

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
        string[] users = [.. Senders.Options.Identities.Where(sender => sender.SignatureForNew == text.Id || sender.SignatureForReply == text.Id).Select(sender => sender.Address).Distinct(),
            .. IsDefault(isReply: false) || IsDefault(isReply: true) ? [Text["Library.allOthers"]] : Array.Empty<string>()];
        if (await Shell.ConfirmAsync(Text.Format("Library.deleteQuestion", text.Name),
            IsTemplate ? Text["Library.deleteTemplate"] : users is [] ? Text["Library.deleteUnused"] : Text.Format("Library.deleteSignature", string.Join(", ", users)), Text["Delete"]))
        {
            hasTried = true;
            await Senders.DeleteSignatureAsync(text.Id);
        }

        bool IsDefault(bool isReply) => Senders.Options.FindDefault(text.AccountId, isReply, Settings.Signatures)?.Id == text.Id;
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
