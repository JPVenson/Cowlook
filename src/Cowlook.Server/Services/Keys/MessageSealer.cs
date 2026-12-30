using Cowlook.Contracts;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Keys;

/// <summary>Signs and encrypts what somebody has written. Whatever is missing stops the message: it never leaves with less protection than was asked for.</summary>
internal sealed class MessageSealer(
    IKeyRepository keys, IKeyLibrary library, IMessageProtector protector, ISettingsService settings, UnlockedKeys unlocked, CurrentSession session, TimeProvider clock)
{
    /// <summary>Each of them gets a message of their own, with all files.</summary>
    private const int MaxHidden = 20;

    /// <summary>Finds the keys for a message that leaves now.</summary>
    /// <returns>Null for a message without protection.</returns>
    /// <exception cref="RequestRefusedException">A key is missing or locked, or there are too many hidden recipients.</exception>
    public async Task<SealPlan?> PrepareAsync(PrincipalScope scope, DraftDto draft, CancellationToken cancellationToken)
    {
        if (!draft.Signs && !draft.Encrypts)
        {
            return null;
        }

        string[] open = [.. draft.To.Concat(draft.Cc).Select(address => address.Address).Distinct(StringComparer.OrdinalIgnoreCase)];
        string[] hidden = [.. draft.Bcc.Select(address => address.Address).Except(open, StringComparer.OrdinalIgnoreCase)];
        if (draft.Encrypts && hidden.Length > MaxHidden)
        {
            throw new RequestRefusedException(ProblemCodes.HiddenRecipients);
        }

        var choices = KeyChoice.Find(await keys.ListAsync(scope, cancellationToken), Read, draft.From.Address, draft.Encrypts ? [.. open, .. hidden] : []);
        if (choices.FirstOrDefault(choice => (!draft.Signs || choice.Signer is not null) && (!draft.Encrypts || (choice.Reader is not null && choice.Missing.Count == 0))) is not { } choice)
        {
            throw new RequestRefusedException(ProblemCodes.KeyMissing, string.Join(", ", choices is [var closest, ..] && closest.Missing.Count > 0 ? closest.Missing : [draft.From.Address]));
        }

        OwnKey? signer = null;
        if (draft.Signs)
        {
            var secret = session.Id is { } id ? unlocked.Find(id, choice.Signer!.Id) : null;
            signer = new(choice.Signer!.Id, choice.Kind, choice.Signer.PublicData, secret?.ToArray() ?? throw new RequestRefusedException(ProblemCodes.KeyLocked, choice.Signer.Id.ToString("D")));
        }

        var autocrypt = choice.Kind == KeyKinds.OpenPgp ? library.WriteAutocrypt((choice.Signer ?? choice.Reader!).PublicData, draft.From.Address, clock.GetUtcNow()) : null;
        if (!draft.Encrypts)
        {
            return new(new(choice.Kind, signer, [], autocrypt), [.. open, .. hidden], []);
        }

        var hidesSubject = await HidesSubjectAsync(scope, cancellationToken);
        if (open.Length == 0)
        {
            // Somebody has to get the message itself. Nobody can tell from it that it is one of several.
            (open, hidden) = (hidden[..1], hidden[1..]);
        }

        return new(OptionsFor(open), open, [.. hidden.Select(address => (address, OptionsFor([address])))]);

        SealOptions OptionsFor(string[] recipients) => new(choice.Kind, signer,
            [.. choice.Recipients.Where(entry => recipients.Contains(entry.Address, StringComparer.OrdinalIgnoreCase)).Select(entry => entry.Key!).Append(choice.Reader!).DistinctBy(key => key.Id)
                .Select(key => new ReadOnlyMemory<byte>(key.PublicData))], autocrypt, hidesSubject);
    }

    /// <summary>The same for the copy in the Drafts folder, which only its writer reads. That needs no passphrase.</summary>
    /// <returns>Null if there is no key for it, and then there can be no copy.</returns>
    public async Task<SealOptions?> PrepareForSelfAsync(PrincipalScope scope, DraftDto draft, CancellationToken cancellationToken) =>
        KeyChoice.Find(await keys.ListAsync(scope, cancellationToken), Read, draft.From.Address, []).FirstOrDefault(choice => choice.Reader is not null) is { } choice
            ? new(choice.Kind, null, [choice.Reader!.PublicData], HidesSubject: await HidesSubjectAsync(scope, cancellationToken)) : null;

    /// <exception cref="RequestRefusedException">One of the keys cannot be used after all.</exception>
    public async Task SealAsync(Stream message, SealOptions options, Stream target, CancellationToken cancellationToken)
    {
        try
        {
            await protector.SealAsync(message, options, target, cancellationToken);
        }
        catch (KeyException)
        {
            throw new RequestRefusedException(ProblemCodes.KeyUnusable);
        }
    }

    private async Task<bool> HidesSubjectAsync(PrincipalScope scope, CancellationToken cancellationToken) => (await settings.GetAsync(scope, cancellationToken)).Values.Mail.Compose.HidesSubject;

    private KeyDescription? Read(StoredKeyDto key) => library.ReadPublic(key.PublicData).FirstOrDefault(found => found.Fingerprint == key.Fingerprint);
}
