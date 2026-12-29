using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Settings;

/// <summary>Own keys for signed and encrypted mail, and the public ones of other people (specs/ui-04, section 6.2).</summary>
public sealed partial class KeySettingsPage : IDisposable
{
    /// <summary>What is asked for at the moment: <c>import</c>, <c>create</c>, <c>others</c>, <c>lookUp</c>, <c>unlock</c> or <c>export</c>.</summary>
    private string? form;
    private KeyInfo? chosenKey;
    private IReadOnlyList<LocalFile> files = [];
    private string filePassword = "";
    private string passphrase = "";
    private string again = "";
    private string name = "";
    private string address = "";
    private string? mistake;
    private bool isBusy;
    private bool hasTried;

    [Inject] private IKeyService Keys { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    private bool IsNew => form is "import" or "create";

    public void Dispose() => Keys.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        Keys.Changed += Refresh;
        return Keys.LoadAsync();
    }

    private void Begin(string kind, KeyInfo? key = null)
    {
        End();
        (form, chosenKey, name, address) = (kind, key, Session.DisplayName, kind == "lookUp" ? "" : Session.MailboxAddress);
    }

    /// <summary>Nothing that was typed stays.</summary>
    private void End() => (form, chosenKey, files, filePassword, passphrase, again, mistake, hasTried) = (null, null, [], "", "", "", null, false);

    private async Task SaveAsync()
    {
        mistake = FindMistake();
        if (mistake is not null || isBusy)
        {
            return;
        }

        isBusy = true;
        try
        {
            hasTried = true;
            if (await RunAsync())
            {
                End();
            }
        }
        finally
        {
            isBusy = false;
        }
    }

    private string? FindMistake() => form is "import" or "others" && files.Count == 0 ? Text["Keys.NoFile"]
        : form is "import" or "others" && files.Any(file => file.Size > KeyImportRequest.MaxBytes) ? Text["Keys.Problem.key-unusable"]
        : IsNew && passphrase.Length < KeyImportRequest.ShortestPassphrase ? Text["Keys.PassphraseHint"]
        : IsNew && passphrase != again ? Text["Keys.PassphraseDiffers"] : null;

    private async Task<bool> RunAsync()
    {
        switch (form)
        {
            case "create":
                return await Keys.CreateAsync(name.Trim(), address.Trim(), passphrase);
            case "lookUp":
                return await Keys.LookUpAsync(address.Trim());
            case "unlock":
                return await Keys.UnlockAsync(chosenKey!.Id, passphrase);
            case "export":
                if (await Keys.ExportAsync(chosenKey!.Id, passphrase) is not { } file)
                {
                    return false;
                }

                await SaveFileAsync(file);
                return true;
            default:
                foreach (var chosen in files)
                {
                    if (await chosen.ReadAsync(CancellationToken.None) is not { Length: > 0 } content)
                    {
                        mistake = Text["Keys.Problem.key-unusable"];
                        return false;
                    }

                    if (!(form == "import" ? await Keys.ImportOwnAsync(content, filePassword, passphrase) : await Keys.ImportOthersAsync(content)))
                    {
                        return false;
                    }
                }

                return true;
        }
    }

    private async Task SavePublicAsync(KeyInfo key)
    {
        if (await Keys.ExportPublicAsync(key.Id) is { } file)
        {
            await SaveFileAsync(file);
        }
    }

    private async Task SaveFileAsync(KeyFile file)
    {
        await using var module = new ScriptModule(Script, "./Components/Settings/KeySettingsPage.razor.js");
        await module.RunAsync("save", file.Name, file.Content);
    }

    private async Task DeleteAsync(KeyInfo key)
    {
        if (await Shell.ConfirmAsync(Text.Format("Keys.DeleteQuestion", key.Name), Text[key.IsOwn ? "Keys.DeleteOwn" : "Keys.DeleteOther"], Text["Delete"]))
        {
            End();
            await Keys.DeleteAsync(key.Id);
        }
    }

    private string Describe(KeyInfo key) => string.Join(" · ", new[]
    {
        key.Kind == "smime" ? "S/MIME" : "OpenPGP", key.Algorithm, key.Issuer is { } issuer ? Text.Format("Signature.issuer", issuer) : null,
        key.ExpiresAt is { } end ? Text.Format(key.CanSign || key.CanEncrypt ? "Keys.Until" : "Keys.Ended", end.ToLocalTime().ToString("d", Text.Culture)) : null,
        key.IsOwn ? Text[key.IsUnlocked ? "Keys.IsUnlocked" : "Keys.IsLocked"] : null
    }.OfType<string>());

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
