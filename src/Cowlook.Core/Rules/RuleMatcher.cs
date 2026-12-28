using Cowlook.Core.Repositories;

namespace Cowlook.Core.Rules;

/// <summary>
/// Decides whether a rule applies to a message that is already there, as the filter of the mail server decides for new mail (architecture/08,
/// section 12). What cowlook does not store, which is the text and most headers, the mail server has to search for before.
/// </summary>
/// <param name="found">For each of <see cref="SearchesOf"/> the numbers of the messages that contain it.</param>
public sealed class RuleMatcher(MailRule rule, OwnAddresses own, IReadOnlyDictionary<RuleSearch, IReadOnlySet<long>> found)
{
    public static IReadOnlyList<RuleSearch> SearchesOf(MailRule rule) =>
        [.. rule.Conditions.Concat(rule.Exceptions).SelectMany(SearchesOf).Distinct()];

    public bool Matches(MessageFactsDto message) =>
        (rule.Match == RuleMatch.Any ? rule.Conditions.Any(condition => Holds(condition, message)) : rule.Conditions.All(condition => Holds(condition, message)))
        && !rule.Exceptions.Any(condition => Holds(condition, message));

    private static IEnumerable<RuleSearch> SearchesOf(RuleCondition condition) => condition switch
    {
        BodyCondition body => body.Values.Select(value => new RuleSearch(null, value)),
        SubjectOrBodyCondition either => either.Values.Select(value => new RuleSearch(null, value)),
        HeaderCondition header => header.Values.Select(value => new RuleSearch(header.Name, value)),
        _ => []
    };

    private static bool Contains(string? text, IReadOnlyList<string> values) => text is not null && values.Any(value => text.Contains(value, StringComparison.OrdinalIgnoreCase));

    private static bool IsOneOf(string? address, IReadOnlyList<string> addresses) => address is not null && addresses.Any(other => MailAddressSyntax.AreSame(other, address));

    private bool Holds(RuleCondition condition, MessageFactsDto message) => condition switch
    {
        AllMessagesCondition => true,
        FromCondition from => IsOneOf(message.From, from.Addresses),
        ToCondition to => message.To.Concat(message.Cc).Any(address => IsOneOf(address, to.Addresses)),
        SubjectCondition subject => Contains(message.Subject, subject.Values),
        SenderAddressCondition sender => Contains(message.From, sender.Values),
        RecipientAddressCondition recipient => message.To.Concat(message.Cc).Any(address => Contains(address, recipient.Values)),
        HasAttachmentCondition => message.HasAttachments,
        SizeCondition size => (size.MinBytes is not { } minimum || message.Size >= minimum) && (size.MaxBytes is not { } maximum || message.Size <= maximum),
        RecipientIsMeCondition me => IsMe(me.Scope, message),
        SubjectOrBodyCondition either => Contains(message.Subject, either.Values) || WasFound(either, message),
        BodyCondition or HeaderCondition => WasFound(condition, message),
        _ => throw new ArgumentException($"The condition {condition.Kind} is unknown.", nameof(condition))
    };

    private bool WasFound(RuleCondition condition, MessageFactsDto message) => SearchesOf(condition).Any(search => found[search].Contains(message.Uid));

    private bool IsMe(RecipientScope scope, MessageFactsDto message)
    {
        var (isTo, isCc) = (message.To.Any(IsMine), message.Cc.Any(IsMine));
        return scope switch
        {
            RecipientScope.To => isTo,
            RecipientScope.Cc => isCc,
            RecipientScope.ToOrCc => isTo || isCc,
            RecipientScope.NotTo => !isTo,
            _ => isTo && message.To.Count + message.Cc.Count == 1
        };
    }

    private bool IsMine(string address) => own.Contains(address) || own.Domains.Contains(MailAddressSyntax.DomainOf(address), StringComparer.OrdinalIgnoreCase);
}
