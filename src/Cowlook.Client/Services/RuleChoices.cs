using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <summary>
/// The entries of the menus in the rule editor. One type of the API can be several entries, for example one for each place in
/// which the own address can stand.
/// </summary>
internal static class RuleChoices
{
    private const long Megabyte = 1024 * 1024;

    public static readonly IReadOnlyList<(string Group, string[] Keys)> Conditions =
    [
        ("people", [RuleConditionTypes.From, RuleConditionTypes.To]),
        ("me", ["recipientIsMe:to", "recipientIsMe:cc", "recipientIsMe:toOrCc", "recipientIsMe:notTo", "recipientIsMe:only"]),
        ("subject", [RuleConditionTypes.Subject, RuleConditionTypes.SubjectOrBody]),
        ("keywords", [RuleConditionTypes.Body, RuleConditionTypes.SenderAddress, RuleConditionTypes.RecipientAddress, RuleConditionTypes.Header]),
        ("message", [RuleConditionTypes.HasAttachment]),
        ("size", ["size:min", "size:max", "size:range"]),
        ("all", [RuleConditionTypes.All])
    ];

    public static readonly IReadOnlyList<(string Group, string[] Keys)> Actions =
    [
        ("organize", [RuleActionTypes.MoveToFolder, RuleActionTypes.CopyToFolder, RuleActionTypes.Delete]),
        ("mark", [RuleActionTypes.MarkAsRead, RuleActionTypes.Flag, RuleActionTypes.Categorize, RuleActionTypes.MarkAsJunk]),
        ("route", [RuleActionTypes.RedirectTo])
    ];

    /// <summary>Only what the mail server supports, without groups that are empty then.</summary>
    public static IEnumerable<(string Group, string[] Keys)> Supported(
        IReadOnlyList<(string Group, string[] Keys)> choices, IReadOnlyCollection<string> supported) => choices
        .Select(choice => (choice.Group, Keys: choice.Keys.Where(key => supported.Contains(TypeOf(key))).ToArray()))
        .Where(choice => choice.Keys.Length > 0);

    public static string TypeOf(string key) => key.Split(':')[0];

    public static string KeyOf(RuleCondition condition) => condition.Type switch
    {
        RuleConditionTypes.RecipientIsMe => $"{condition.Type}:{condition.Scope}",
        RuleConditionTypes.Size => condition switch
        {
            { MaxBytes: null } => "size:min",
            { MinBytes: null } => "size:max",
            _ => "size:range"
        },
        _ => condition.Type
    };

    /// <summary>A condition of this kind that takes over what fits from the one before.</summary>
    public static RuleCondition Create(string key, RuleCondition? before) => TypeOf(key) switch
    {
        RuleConditionTypes.From or RuleConditionTypes.To => new(key, Addresses: before?.Addresses ?? []),
        RuleConditionTypes.RecipientIsMe => new(RuleConditionTypes.RecipientIsMe, Scope: key[(key.IndexOf(':', StringComparison.Ordinal) + 1)..]),
        RuleConditionTypes.HasAttachment or RuleConditionTypes.All => new(key),
        RuleConditionTypes.Size => new(RuleConditionTypes.Size,
            MinBytes: key == "size:max" ? null : before?.MinBytes ?? Megabyte, MaxBytes: key == "size:min" ? null : before?.MaxBytes ?? 10 * Megabyte),
        _ => new(key, Values: before?.Values ?? [], Name: before?.Name)
    };

    public static RuleAction Create(string type, RuleAction? before) => type switch
    {
        RuleActionTypes.MoveToFolder or RuleActionTypes.CopyToFolder => new(type, before?.FolderId),
        RuleActionTypes.RedirectTo => new(type, Recipients: before?.Recipients ?? []),
        RuleActionTypes.Categorize => new(type, Category: before?.Category),
        _ => new(type)
    };
}
