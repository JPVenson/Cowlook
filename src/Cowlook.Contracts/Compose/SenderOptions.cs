namespace Cowlook.Contracts;

/// <summary>What somebody can write in the From field, and how large a message can be.</summary>
/// <param name="Domains">Domains to complete a typed name with, the own one first.</param>
/// <param name="CanType">Whether an address can be typed at all.</param>
/// <param name="Grants">What the mail server lists.</param>
/// <param name="MaxMessageBytes">The largest message the mail server takes, with its files as they travel, or null if it names no limit.</param>
public sealed record SenderOptions(IReadOnlyList<Identity> Identities, IReadOnlyList<Signature> Signatures, IReadOnlyList<string> Domains, bool CanType,
    IReadOnlyList<SenderGrant> Grants, long? MaxMessageBytes = null)
{
    /// <summary>The signature a message begins with. Server and browser decide alike, because the browser exchanges it when the sender changes.</summary>
    /// <param name="profile">The sender or the pattern that applies to the address, or null if there is none.</param>
    /// <param name="defaults">What the settings say about whole accounts.</param>
    public Signature? ChooseSignature(Guid accountId, Identity? profile, bool isReply, IReadOnlyList<AccountSignatures>? defaults)
    {
        if (ChoiceOf(profile) == Signature.None)
        {
            return null;
        }

        // An address nobody has described is treated like the usual sender, unless the account has something for it.
        return Find(ChoiceOf(profile)) ?? FindDefault(accountId, isReply, defaults)
            ?? (profile is null ? Find(ChoiceOf(Identities.FirstOrDefault(identity => identity.AccountId == accountId && identity.IsDefault))) : null);

        Guid? ChoiceOf(Identity? identity) => isReply ? identity?.SignatureForReply : identity?.SignatureForNew;
    }

    /// <summary>The signature of a whole account, or null. One that was deleted is none.</summary>
    public Signature? FindDefault(Guid accountId, bool isReply, IReadOnlyList<AccountSignatures>? defaults) =>
        defaults?.FirstOrDefault(entry => entry.AccountId == accountId) is { } chosen ? Find(isReply ? chosen.ForReply : chosen.ForNew) : null;

    private Signature? Find(Guid? id) => Signatures.FirstOrDefault(signature => signature.Id == id && !signature.IsTemplate);
}
