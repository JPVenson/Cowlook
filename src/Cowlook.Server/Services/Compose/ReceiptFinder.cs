using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Compose;

/// <summary>Finds out whether a message asks for a receipt (RFC 8098, section 2.1).</summary>
internal sealed class ReceiptFinder(IMessageRepository messages, IFolderRepository folders, ISenderService senders)
{
    /// <summary>Every program understands it (RFC 3503): this message has its answer.</summary>
    public const string Answered = "$mdnsent";

    /// <summary>What the person has written asks nobody, and spam must not learn that somebody reads it.</summary>
    private static readonly string?[] SilentFolders = [FolderRoles.Sent, FolderRoles.Drafts, FolderRoles.Junk];

    /// <returns>Null if nobody asks, or has an answer, or must not get one.</returns>
    public async Task<ReceiptRequest?> FindAsync(PrincipalScope scope, MessageDetail message, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
    {
        var summary = message.Summary;
        if (ReadAsker(headers) is not { } asker || summary.From is not { } sender || summary.IsDraft
            || await messages.ListTargetsAsync(scope, [new(summary.Id)], cancellationToken) is not [var target] || target.Keywords.Contains(Answered, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        var role = (await folders.FindAsync(scope, new(summary.FolderId), cancellationToken))?.Role;
        if (SilentFolders.Contains(role))
        {
            return null;
        }

        var own = (await senders.GetOptionsAsync(scope, cancellationToken)).Identities.Select(identity => identity.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return own.Contains(asker) || own.Contains(sender.Address) ? null
            : asker.Equals(sender.Address, StringComparison.OrdinalIgnoreCase) ? new(sender, IsFromSender: true) : new(new(null, asker), IsFromSender: false);
    }

    /// <summary>Exactly one address. With several, or with something else in it, the request is not worth an answer.</summary>
    private static string? ReadAsker(IReadOnlyDictionary<string, string> headers)
    {
        if (!headers.TryGetValue("Disposition-Notification-To", out var value))
        {
            return null;
        }

        var (start, end) = (value.LastIndexOf('<'), value.LastIndexOf('>'));
        var address = (start >= 0 && end > start ? value[(start + 1)..end] : value).Trim();
        return value.Count(sign => sign == '<') <= 1 && AddressPattern.IsAddress(address) ? address : null;
    }
}
