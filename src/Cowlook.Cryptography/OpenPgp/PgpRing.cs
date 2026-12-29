using Cowlook.Core.Cryptography;
using MimeKit;
using MimeKit.Cryptography;
using Org.BouncyCastle.Bcpg.OpenPgp;

namespace Cowlook.Cryptography.OpenPgp;

/// <summary>The keys at hand for one message, as the mail library asks for them. Nothing is looked up at a key server.</summary>
internal sealed class PgpRing : OpenPgpContext
{
    private readonly KeyRing _keys;
    private readonly (OwnKey Key, PgpPublicKeyRing Public, PgpSecretKeyRing? Secret)[] _own;

    public PgpRing(KeyRing keys)
    {
        _keys = keys;
        _own = [.. keys.Own.Where(key => key.Kind == KeyKinds.OpenPgp).Select(key => (key, new PgpPublicKeyRing(key.PublicData.ToArray()),
            key.Secret is { } secret ? new PgpSecretKeyRing(secret) : null))];
        AutoKeyRetrieve = false;
        DefaultEncryptionAlgorithm = EncryptionAlgorithm.Aes256;
    }

    /// <summary>Own keys that would have helped but are locked.</summary>
    public HashSet<Guid> Missing { get; } = [];

    /// <summary>The error did not come from the message but from the place where the keys are, so nothing can be said about the message.</summary>
    public bool HasLookupFailed { get; private set; }

    /// <summary>Keys without a password, see <see cref="PgpKeys.RemovePassword"/>.</summary>
    protected override string GetPasswordForKey(PgpSecretKey key) => "";

    protected override PgpSecretKey GetSecretKey(long keyId, CancellationToken cancellationToken)
    {
        // 0 stands for a recipient who shall not be named.
        foreach (var (key, publicRing, secret) in _own)
        {
            if (keyId != 0 && publicRing.GetPublicKey(keyId) is null)
            {
                continue;
            }

            if (secret is null)
            {
                Missing.Add(key.Id);
                continue;
            }

            var wanted = keyId != 0 ? secret.GetSecretKey(keyId) : secret.GetSecretKeys().FirstOrDefault(candidate => candidate.PublicKey.IsEncryptionKey && !candidate.IsPrivateKeyEmpty);
            if (wanted is { IsPrivateKeyEmpty: false })
            {
                return wanted;
            }
        }

        throw new PrivateKeyNotFoundException(keyId, "None of the keys fits.");
    }

    protected override async Task<PgpPublicKeyRing?> GetPublicKeyRingAsync(long keyId, CancellationToken cancellationToken)
    {
        if (_own.FirstOrDefault(own => own.Public.GetPublicKey(keyId) is not null).Public is { } own)
        {
            return own;
        }

        byte[]? found;
        try
        {
            found = await _keys.OthersAsync(keyId, cancellationToken);
        }
        catch
        {
            HasLookupFailed = true;
            throw;
        }

        return found is null ? null : new(found);
    }

    protected override PgpPublicKeyRing? GetPublicKeyRing(long keyId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public override IList<PgpPublicKey> GetPublicKeys(IEnumerable<MailboxAddress> mailboxes, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override PgpSecretKey GetSigningKey(MailboxAddress mailbox, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override bool CanSign(MailboxAddress signer, CancellationToken cancellationToken = default) => false;

    public override bool CanEncrypt(MailboxAddress mailbox, CancellationToken cancellationToken = default) => false;

    public override void Import(PgpPublicKeyRing keyring, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override void Import(PgpPublicKeyRingBundle bundle, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override void Import(PgpSecretKeyRing keyring, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override void Import(PgpSecretKeyRingBundle bundle, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override void Export(IEnumerable<MailboxAddress> mailboxes, Stream stream, bool armor, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override Task ExportAsync(IEnumerable<MailboxAddress> mailboxes, Stream stream, bool armor, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override MimePart Export(IEnumerable<MailboxAddress> mailboxes, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override Task<MimePart> ExportAsync(IEnumerable<MailboxAddress> mailboxes, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
