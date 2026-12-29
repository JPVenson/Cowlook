using Cowlook.Contracts;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Keys;

/// <summary>Signs and encrypts what somebody has written. Whatever is missing stops the message: it never leaves with less protection than was asked for.</summary>
internal sealed class MessageSealer(IKeyRepository keys, IKeyLibrary library, IMessageProtector protector, UnlockedKeys unlocked, CurrentSession session, TimeProvider clock)
{
    /// <summary>Finds the keys for a message that leaves now.</summary>
    /// <returns>Null for a message without protection.</returns>
    /// <exception cref="RequestRefusedException">A key is missing or locked, or hidden recipients would be seen.</exception>
    public async Task<SealOptions?> PrepareAsync(PrincipalScope scope, DraftDto draft, CancellationToken cancellationToken)
    {
        if (!draft.Signs && !draft.Encrypts)
        {
            return null;
        }

        if (draft.Encrypts && draft.Bcc.Count > 0)
        {
            // An encrypted message names the key of everybody who can open it.
            throw new RequestRefusedException(ProblemCodes.HiddenRecipients);
        }

        string[] recipients = draft.Encrypts ? [.. draft.To.Concat(draft.Cc).Select(address => address.Address)] : [];
        var choices = KeyChoice.Find(await keys.ListAsync(scope, cancellationToken), Read, draft.From.Address, recipients);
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

        return new(choice.Kind, signer, draft.Encrypts ? [.. choice.Recipients.Select(entry => entry.Key!).Append(choice.Reader!).DistinctBy(key => key.Id).Select(key => new ReadOnlyMemory<byte>(key.PublicData))] : [],
            choice.Kind == KeyKinds.OpenPgp ? library.WriteAutocrypt((choice.Signer ?? choice.Reader!).PublicData, draft.From.Address, clock.GetUtcNow()) : null);
    }

    /// <summary>The same for the copy in the Drafts folder, which only its writer reads. That needs no passphrase.</summary>
    /// <returns>Null if there is no key for it, and then there can be no copy.</returns>
    public async Task<SealOptions?> PrepareForSelfAsync(PrincipalScope scope, DraftDto draft, CancellationToken cancellationToken) =>
        KeyChoice.Find(await keys.ListAsync(scope, cancellationToken), Read, draft.From.Address, []).FirstOrDefault(choice => choice.Reader is not null) is { } choice
            ? new(choice.Kind, null, [choice.Reader!.PublicData]) : null;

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

    private KeyDescription? Read(StoredKeyDto key) => library.ReadPublic(key.PublicData).FirstOrDefault(found => found.Fingerprint == key.Fingerprint);
}
