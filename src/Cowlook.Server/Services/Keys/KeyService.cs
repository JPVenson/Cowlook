using System.Security.Cryptography;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services.Keys;

internal sealed class KeyService(
    IKeyRepository keys, IKeyLibrary library, UnlockedKeys unlocked, CurrentSession session, IDataProtectionProvider protection, IAuditRepository audit, IUnitOfWork unitOfWork,
    IAccountRepository accounts, MailServers servers, PublishingOptions publishing, TimeProvider clock) : IKeyService
{
    private const int MostKeys = 1000;
    private const int YearsOfNewKeys = 3;
    private readonly IDataProtector _protector = protection.CreateProtector("Cowlook.Key.v1");

    public async Task<KeyList> ListAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var mailboxes = await ListMailboxesAsync(scope, cancellationToken);
        return new([.. (await keys.ListAsync(scope, cancellationToken)).Select(key => ToInfo(key, mailboxes))]);
    }

    public Task<KeyList> ImportAsync(PrincipalScope scope, KeyImportRequest request, CancellationToken cancellationToken)
    {
        if (request.Passphrase is not { } passphrase)
        {
            return AddOthersAsync(scope, library.ReadPublic(request.File), cancellationToken);
        }

        try
        {
            return AddAsync(scope, [.. library.ReadPairs(request.File, request.Password ?? "").Select(pair => (pair.Description, (byte[]?)pair.Secret))], passphrase, cancellationToken);
        }
        catch (KeyException exception)
        {
            throw new RequestRefusedException(exception.Problem == KeyProblem.WrongPassword ? ProblemCodes.PassphraseWrong : ProblemCodes.KeyUnusable);
        }
    }

    public Task<KeyList> AddOthersAsync(PrincipalScope scope, IReadOnlyList<KeyDescription> found, CancellationToken cancellationToken) =>
        found.Count == 0 ? throw new RequestRefusedException(ProblemCodes.KeyUnusable) : AddAsync(scope, [.. found.Select(key => (key, (byte[]?)null))], null, cancellationToken);

    public async Task<KeyCheck> CheckAsync(PrincipalScope scope, KeyCheckRequest request, CancellationToken cancellationToken) =>
        new([.. KeyChoice.Find(await keys.ListAsync(scope, cancellationToken), Read, request.From, request.Recipients).Select(choice => new KeyCheckKind(choice.Kind, choice.Signer?.Id,
            choice.Signer is { } signer && session.Id is { } id && unlocked.Find(id, signer.Id) is not null, choice.Reader is not null, choice.Missing,
            [.. choice.Recipients.Where(entry => entry.Key is { IsConfirmed: false, ProtectedSecret: null } key && !library.IsVouchedFor(key.Kind, key.PublicData)).Select(entry => entry.Address)]))]);

    public async Task<KeyFile> ExportPublicAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var key = (await keys.ListAsync(scope, cancellationToken)).FirstOrDefault(key => key.Id == id) ?? throw new ResourceNotFoundException("key");
        return new(FileNames.Clean($"{key.Addresses[0]}{(key.Kind == KeyKinds.OpenPgp ? ".public.asc" : ".cer")}"), library.ExportPublic(key.Kind, key.PublicData));
    }

    public Task<KeyList> CreateAsync(PrincipalScope scope, KeyCreateRequest request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var pair = library.Create(request.Name, request.Address, now, now.AddYears(YearsOfNewKeys));
        return AddAsync(scope, [(pair.Description, pair.Secret)], request.Passphrase, cancellationToken);
    }

    public async Task<KeyList> UnlockAsync(PrincipalScope scope, Guid id, string passphrase, CancellationToken cancellationToken)
    {
        var key = await FindOwnAsync(scope, id, cancellationToken);
        unlocked.Add(scope.PrincipalId, SessionOf(), id, Open(key, passphrase));
        return await ListAsync(scope, cancellationToken);
    }

    public Task<KeyList> LockAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        unlocked.Forget(SessionOf(), id);
        return ListAsync(scope, cancellationToken);
    }

    public async Task<KeyList> UpdateAsync(PrincipalScope scope, Guid id, KeyPatch patch, CancellationToken cancellationToken)
    {
        var key = (await keys.ListAsync(scope, cancellationToken)).FirstOrDefault(key => key.Id == id) ?? throw new ResourceNotFoundException("key");
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            key = key with { IsConfirmed = patch.IsConfirmed ?? key.IsConfirmed };
            if (patch.IsPublished is { } isPublished)
            {
                var addresses = isPublished ? PublishableAddressesOf(key, await ListMailboxesAsync(scope, cancellationToken)) : [];
                key = key with { PublishedAs = isPublished && addresses.Count == 0 ? throw new ResourceNotFoundException("address") : [.. addresses.Select(address => KeyDirectoryName.Of(address).ToString())] };
                Note(scope, isPublished ? AuditEvents.KeyPublished : AuditEvents.KeyWithdrawn, key);
            }

            await keys.PutAsync(scope, key, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return await ListAsync(scope, cancellationToken);
    }

    public async Task<KeyList> DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        if ((await keys.ListAsync(scope, cancellationToken)).FirstOrDefault(key => key.Id == id) is { } key)
        {
            await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
            await keys.DeleteAsync(scope, id, cancellationToken);
            Note(scope, AuditEvents.KeyRemoved, key);
            await transaction.CommitAsync(cancellationToken);
            unlocked.Forget(id);
        }

        return await ListAsync(scope, cancellationToken);
    }

    public async Task<KeyFile> ExportAsync(PrincipalScope scope, Guid id, string passphrase, CancellationToken cancellationToken)
    {
        var key = await FindOwnAsync(scope, id, cancellationToken);
        var secret = Open(key, passphrase);
        try
        {
            var content = library.Export(key.Kind, key.PublicData, secret, passphrase);
            await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
            Note(scope, AuditEvents.KeyExported, key);
            await transaction.CommitAsync(cancellationToken);
            return new(FileNames.Clean($"{key.Addresses[0]}{(key.Kind == KeyKinds.OpenPgp ? ".asc" : ".p12")}"), content);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    public async Task<KeyRing> OpenRingAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var own = (await keys.ListAsync(scope, cancellationToken)).Where(key => key.ProtectedSecret is not null);
        return new([.. own.Select(key => new OwnKey(key.Id, key.Kind, key.PublicData, session.Id is { } id ? unlocked.Find(id, key.Id)?.ToArray() : null))],
            async (keyId, token) => (await keys.FindByKeyIdAsync(scope, keyId, token))?.PublicData);
    }

    private SessionId SessionOf() => session.Id ?? throw new InvalidOperationException("Only somebody who is signed in can unlock a key.");

    private async Task<KeyList> AddAsync(PrincipalScope scope, IReadOnlyList<(KeyDescription Key, byte[]? Secret)> found, string? passphrase, CancellationToken cancellationToken)
    {
        var known = await keys.ListAsync(scope, cancellationToken);
        if (known.Count + found.Count > MostKeys)
        {
            throw new RequestRefusedException(ProblemCodes.LimitExceeded);
        }

        var now = clock.GetUtcNow();
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            foreach (var (key, secret) in found.DistinctBy(entry => entry.Key.Fingerprint))
            {
                var before = known.FirstOrDefault(other => other.Fingerprint == key.Fingerprint);
                var stored = new StoredKeyDto(before?.Id ?? Guid.CreateVersion7(), key.Kind, key.Fingerprint, key.Name, key.Addresses, key.Algorithm, key.Issuer, key.CreatedAt, key.ExpiresAt, key.PublicData.ToArray(), key.KeyIds,
                    secret is null ? null : _protector.Protect(library.Protect(secret, passphrase!)), before?.IsConfirmed == true, now, before?.PublishedAs);
                await keys.PutAsync(scope, stored, cancellationToken);
                Note(scope, AuditEvents.KeyAdded, stored);
                if (secret is not null && session.Id is { } current)
                {
                    // Whoever has just entered the passphrase does not have to do it again.
                    unlocked.Add(scope.PrincipalId, current, stored.Id, secret);
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }

        return await ListAsync(scope, cancellationToken);
    }

    private async Task<StoredKeyDto> FindOwnAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await keys.ListAsync(scope, cancellationToken)).FirstOrDefault(key => key.Id == id && key.ProtectedSecret is not null) ?? throw new ResourceNotFoundException("key");

    private byte[] Open(StoredKeyDto key, string passphrase)
    {
        try
        {
            return library.TryOpen(_protector.Unprotect(key.ProtectedSecret!), passphrase) ?? throw new RequestRefusedException(ProblemCodes.PassphraseWrong);
        }
        catch (CryptographicException)
        {
            // The key ring of the server is another one than when the key was added.
            throw new RequestRefusedException(ProblemCodes.KeyUnusable);
        }
    }

    private void Note(PrincipalScope scope, string name, StoredKeyDto key) =>
        audit.Add(new(clock.GetUtcNow(), name, key.ProtectedSecret is null ? "other" : "own", scope.PrincipalId, SessionId: session.Id, Detail: $"{key.Kind} {key.Fingerprint}"));

    /// <summary>Whether a key can still be used changes with the time, so it is read from the key and not from the store.</summary>
    private KeyDescription? Read(StoredKeyDto key) => library.ReadPublic(key.PublicData).FirstOrDefault(found => found.Fingerprint == key.Fingerprint);

    private async Task<IReadOnlyList<string>> ListMailboxesAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        publishing.Keys ? [.. (await accounts.ListAsync(scope, cancellationToken)).Where(account => account.BackEndId == servers.Own.Id).Select(account => account.Address)] : [];

    /// <summary>
    /// Whoever finds a key in the directory of a domain takes it for genuine. So nobody publishes one for an address that is not a mailbox of
    /// theirs on this server, neither for an alias others may have as well nor for a mailbox somewhere else.
    /// </summary>
    private IReadOnlyList<string> PublishableAddressesOf(StoredKeyDto key, IReadOnlyList<string> mailboxes) => key.Kind != KeyKinds.OpenPgp || key.ProtectedSecret is null ? []
        : [.. mailboxes.Where(mailbox => key.Addresses.Contains(mailbox.ToLowerInvariant()) && library.ExportFor(key.PublicData, mailbox, clock.GetUtcNow()) is not null)];

    private KeyInfo ToInfo(StoredKeyDto key, IReadOnlyList<string> mailboxes)
    {
        var now = Read(key);
        return new(key.Id, key.Kind, key.Fingerprint, key.Name, key.Addresses, key.Algorithm, key.Issuer, key.CreatedAt, key.ExpiresAt, key.ProtectedSecret is not null,
            key.ProtectedSecret is not null && session.Id is { } id && unlocked.Find(id, key.Id) is not null, key.IsConfirmed, now?.CanSign == true, now?.CanEncrypt == true,
            PublishableAddressesOf(key, mailboxes), publishing.Keys && key.PublishedAs is { Count: > 0 });
    }
}
