using System.Globalization;
using System.Text.RegularExpressions;
using Cowlook.Contracts;
using Cowlook.Providers.Mailcow.Api;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>
/// The spam filter and the protected ways of one mailbox (architecture/02, section 5.7). An administrator's key may change those of everybody, so
/// the mailbox is always the one of the grant, and an entry is deleted only if it is in the list of that mailbox.
/// </summary>
internal sealed partial class ProtectionDesk(IMailcowApi api)
{
    /// <summary>mailcow has no limit of its own, and its filter reads every entry of everybody.</summary>
    private const int MostSenders = 500;

    /// <returns>Null if the mailbox is gone.</returns>
    public async Task<MailProtection?> ReadAsync(string mailbox, CancellationToken cancellationToken)
    {
        if (await api.FindTransportAsync(mailbox, cancellationToken) is not { } transport)
        {
            return null;
        }

        var (junk, refuse) = await api.GetSpamScoreAsync(mailbox, cancellationToken);
        var usual = await api.GetSpamScoreAsync(null, cancellationToken);
        return new((junk, refuse) == usual ? JunkStrictness.Usual : (junk, refuse) == ScoreFor(JunkStrictness.Strict, usual) ? JunkStrictness.Strict
                : (junk, refuse) == ScoreFor(JunkStrictness.Lenient, usual) ? JunkStrictness.Lenient : JunkStrictness.Own,
            junk, refuse,
            [.. (await api.ListSendersAsync(mailbox, cancellationToken)).Select(sender => new FilteredSender(sender.Pattern, sender.IsTrusted, IsForDomain: !IsOwn(sender, mailbox)))
                .OrderBy(sender => sender.Pattern.TrimStart('*', '@'), StringComparer.Ordinal)],
            transport.QuarantineMail, transport.QuarantineKinds switch { "reject" => "refused", "add_header" => "junk", _ => "all" }, transport.EncryptedArrival, transport.EncryptedSending);
    }

    /// <returns>False if a sender cannot be written the way mailcow wants, or if there are too many already.</returns>
    public async Task<bool> ChangeAsync(string mailbox, MailProtectionPatch patch, CancellationToken cancellationToken)
    {
        if (patch.Sender is { } listing && !await ListAsync(mailbox, listing, cancellationToken))
        {
            return false;
        }

        if (patch.Strictness is { } strictness)
        {
            await api.SetSpamScoreAsync(mailbox, strictness == JunkStrictness.Usual ? null : ScoreFor(strictness, await api.GetSpamScoreAsync(null, cancellationToken)), cancellationToken);
        }

        if (patch.HeldBackMail is { } often)
        {
            await api.SetQuarantineMailAsync(mailbox, often, cancellationToken);
        }

        if (patch.HeldBackKinds is { } kinds)
        {
            await api.SetQuarantineKindsAsync(mailbox, kinds switch { "refused" => "reject", "junk" => "add_header", _ => "all" }, cancellationToken);
        }

        if (patch.EncryptedArrival is not null || patch.EncryptedSending is not null)
        {
            await api.SetEncryptedWaysAsync(mailbox, patch.EncryptedArrival, patch.EncryptedSending, cancellationToken);
        }

        return true;
    }

    /// <summary>Only the way to the junk folder becomes shorter or longer. What is refused is refused as before, because nobody would see a mistake there.</summary>
    private static (double Junk, double Refuse) ScoreFor(string strictness, (double Junk, double Refuse) usual) => strictness switch
    {
        JunkStrictness.Strict => (Math.Round(usual.Junk * 0.6, 1), usual.Refuse),
        JunkStrictness.Lenient => (Math.Round(Math.Min(usual.Junk * 1.6, Math.Max(usual.Refuse - 0.5, usual.Junk)), 1), usual.Refuse),
        _ => usual
    };

    private static bool IsOwn(MailcowListedSender sender, string mailbox) => sender.Owner.Equals(mailbox, StringComparison.OrdinalIgnoreCase);

    private async Task<bool> ListAsync(string mailbox, SenderListing listing, CancellationToken cancellationToken)
    {
        if (ToPattern(listing.Pattern) is not { } pattern)
        {
            return false;
        }

        MailcowListedSender[] own = [.. (await api.ListSendersAsync(mailbox, cancellationToken)).Where(sender => IsOwn(sender, mailbox))];
        MailcowListedSender[] same = [.. own.Where(sender => sender.Pattern.Equals(pattern, StringComparison.OrdinalIgnoreCase))];
        if (listing.IsTrusted is { } wanted && same.Any(sender => sender.IsTrusted == wanted))
        {
            return true;
        }

        if (listing.IsTrusted is not null && own.Length - same.Length >= MostSenders)
        {
            return false;
        }

        // mailcow keeps a sender in one of its lists only.
        foreach (var sender in same)
        {
            await api.DeleteSenderAsync(sender.Id, cancellationToken);
        }

        if (listing.IsTrusted is { } isTrusted)
        {
            await api.AddSenderAsync(mailbox, pattern, isTrusted, cancellationToken);
        }

        return true;
    }

    /// <summary>mailcow compares the whole address, with <c>*</c> for anything, and takes few characters.</summary>
    private static string? ToPattern(string typed)
    {
        var text = typed.Trim().ToLowerInvariant();
        var at = text.LastIndexOf('@');
        try
        {
            var domain = new IdnMapping().GetAscii(text[(at + 1)..].TrimStart('.'));
            text = $"{(at <= 0 ? "*" : text[..at])}@{domain}";
        }
        catch (ArgumentException)
        {
            return null;
        }

        return Pattern().IsMatch(text) ? text : null;
    }

    [GeneratedRegex(@"^(\*|[a-z0-9_.-]+)@[a-z0-9-]+(\.[a-z0-9-]+)+$")]
    private static partial Regex Pattern();
}
