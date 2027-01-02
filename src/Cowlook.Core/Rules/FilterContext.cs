using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Rules;

/// <summary>What a filter needs to know about the rest of the account. The caller builds it anew for every call.</summary>
public sealed record FilterContext
{
    /// <summary>
    /// Paths of the folders that can be a target, as the mail server spells them. Of shared folders only those into which the owner lets mail be delivered.
    /// </summary>
    public required IReadOnlyDictionary<FolderId, string> Folders { get; init; }

    /// <summary>What the path of every folder of somebody else begins with, for example <c>Shared/</c>. Empty if nobody has looked.</summary>
    public IReadOnlyList<string> ForeignRoots { get; init; } = [];

    /// <summary>One of <see cref="Folders"/>, or null when the account has none.</summary>
    public FolderId? TrashFolder { get; init; }

    /// <summary>One of <see cref="Folders"/>, or null when the account has none.</summary>
    public FolderId? JunkFolder { get; init; }

    public required OwnAddresses OwnAddresses { get; init; }

    /// <summary>Main address of the mailbox. Automatic replies use it when <see cref="Sender"/> is not an own address.</summary>
    public required string MailboxAddress { get; init; }

    /// <summary>The primary identity.</summary>
    public required ReplySender Sender { get; init; }

    public SpamGuard? Guard { get; init; } = SpamGuard.Mailcow;

    public RedirectPolicy RedirectPolicy { get; init; } = RedirectPolicy.Unrestricted;

    /// <summary>
    /// <see cref="FilterSnapshot.CowlookScript"/>'s revision after cowlook's last write, from the store. With it a script of an
    /// older version of cowlook is still recognised.
    /// </summary>
    public string? WrittenRevision { get; init; }

    /// <summary>Null for an unknown folder and for one whose name no filter can contain, because of control characters.</summary>
    public string? PathOf(FolderId? folder) =>
        folder is { } id && Folders.GetValueOrDefault(id) is { Length: > 0 } path && FilterText.IsSingleLine(path) ? path : null;
}
