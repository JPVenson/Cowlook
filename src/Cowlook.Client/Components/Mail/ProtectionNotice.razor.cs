using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>What is to be thought of a signed or encrypted message, and the field for the passphrase if it is needed (specs/ui-02, section 9.11).</summary>
public sealed partial class ProtectionNotice
{
    private string passphrase = "";
    private bool isBusy;
    private bool hasTried;

    [Inject] private IKeyService Keys { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public MessageProtection Protection { get; set; } = default!;

    private async Task UnlockAsync()
    {
        if (isBusy || passphrase.Length == 0 || Protection.KeyIds is not [var key, ..])
        {
            return;
        }

        // The field is empty at once, whatever the answer is.
        var entered = passphrase;
        (passphrase, isBusy, hasTried) = ("", true, true);
        await Keys.UnlockAsync(key, entered);
        isBusy = false;
    }

    private string Details(SignatureNotice signature) => string.Join(" · ", new[]
    {
        signature.Issuer is { } issuer ? Text.Format("Signature.issuer", issuer) : null,
        signature.SignedAt is { } at ? Text.Format("Signature.at", at.ToLocalTime().ToString("g", Text.Culture)) : null,
        signature.Fingerprint is { } fingerprint ? MailText.Fingerprint(fingerprint) : null
    }.OfType<string>());
}
