using System.Text.RegularExpressions;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Compose;

/// <summary>Who gets an answer, from whom, and under which subject (specs/ui-03, section 13; architecture/07, section 7).</summary>
/// <param name="AddressToCheck">An own address that no identity has yet, or null.</param>
internal sealed partial record ReplyPlan(
    string From, string? AddressToCheck, IReadOnlyList<RemoteAddress> To, IReadOnlyList<RemoteAddress> Cc, string Subject)
{
    /// <param name="mode"><c>reply</c>, <c>replyAll</c> or <c>forward</c>.</param>
    /// <param name="candidates">Addresses the person writes from. The default is the first.</param>
    /// <param name="deliveredTo">The address the server delivered the message to, or null if that is not certain.</param>
    public static ReplyPlan Create(string mode, MessageDetailDto original, IReadOnlyList<string> candidates, string mailbox, string? deliveredTo)
    {
        var author = original.Message.From;
        var isOwnMessage = author is not null && IsOneOf(author.Address, candidates);
        var recipients = original.To.Concat(original.Cc).Select(address => address.Address).ToArray();
        var known = isOwnMessage ? author!.Address
            : deliveredTo is not null && Find(deliveredTo, candidates) is { } byDelivery ? byDelivery
            : recipients.Select(address => Find(address, candidates)).FirstOrDefault(address => address is not null);
        var toCheck = !isOwnMessage && deliveredTo is not null && Find(deliveredTo, candidates) is null ? deliveredTo : null;
        var from = known ?? candidates[0];
        var subject = original.Message.Subject ?? "";
        if (mode == "forward")
        {
            return new(from, toCheck, [], [], ForwardSubject(subject));
        }

        string[] own = [.. candidates, mailbox, .. deliveredTo is null ? Array.Empty<string>() : [deliveredTo]];
        IReadOnlyList<RemoteAddress> target = original.ReplyTo.Count != 0 ? original.ReplyTo : author is null ? [] : [author];
        IReadOnlyList<RemoteAddress> to, cc;
        if (isOwnMessage)
        {
            (to, cc) = (original.To, mode == "replyAll" ? original.Cc : []);
        }
        else
        {
            to = mode == "replyAll" ? Distinct(target.Concat(original.To.Where(address => !IsOneOf(address.Address, own)))) : Distinct(target);
            cc = mode == "replyAll" ? Distinct(original.Cc.Where(address => !IsOneOf(address.Address, own) && !IsOneOf(address.Address, [.. to.Select(item => item.Address)]))) : [];
        }

        return new(from, toCheck, to, cc, ReplyPrefix().IsMatch(subject) ? subject : $"RE: {subject}");
    }

    public static string ForwardSubject(string subject) => ForwardPrefix().IsMatch(subject) ? subject : $"FW: {subject}";

    public static bool IsForward(string? subject) => subject is not null && ForwardPrefix().IsMatch(subject);

    private static string? Find(string address, IReadOnlyList<string> candidates) =>
        candidates.FirstOrDefault(candidate => candidate.Equals(address, StringComparison.OrdinalIgnoreCase));

    private static bool IsOneOf(string address, IReadOnlyList<string> addresses) => addresses.Any(other =>
        AddressPattern.WithoutTag(other).Equals(AddressPattern.WithoutTag(address), StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<RemoteAddress> Distinct(IEnumerable<RemoteAddress> addresses) =>
        [.. addresses.DistinctBy(address => address.Address, StringComparer.OrdinalIgnoreCase)];

    [GeneratedRegex(@"^\s*(re|aw|antw|sv|vs|ref|rif|r|odp|ynt)(\[\d+\])?\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReplyPrefix();

    [GeneratedRegex(@"^\s*(fwd?|wg|tr|vl|vb|doorst|rv|enc|pd|i)(\[\d+\])?\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForwardPrefix();
}
