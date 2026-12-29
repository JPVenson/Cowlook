using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// The rules cowlook makes when somebody ignores a conversation or always moves the mail of a sender. They are known by what they do and not by
/// their name, which the person can change.
/// </summary>
internal static class FilingRules
{
    /// <summary>Of ids of messages. Every new message is compared with all of them, so the oldest ones are given up.</summary>
    public const int MostIds = 500;

    /// <summary>What a condition takes.</summary>
    private const int MostValues = 100;
    private const int LongestId = 900;

    /// <summary>An answer names what it answers in one of these, or in both.</summary>
    private static readonly string[] _headers = ["References", "In-Reply-To"];

    /// <summary>Whether a rule throws answers to certain messages away, and nothing else.</summary>
    public static bool Ignores(RuleEntry rule) =>
        rule is { Enabled: true, Match: "any", Conditions.Count: > 0, Exceptions: [], Actions: [{ Type: RuleActionTypes.Delete }] }
        && rule.Conditions.All(condition => condition.Type == RuleConditionTypes.Header && _headers.Contains(condition.Name, StringComparer.OrdinalIgnoreCase));

    /// <summary>Whether a rule puts mail of certain people into a folder, and nothing else.</summary>
    public static bool Moves(RuleEntry rule) =>
        rule is { Enabled: true, Conditions: [{ Type: RuleConditionTypes.From, Addresses: not null }], Exceptions: [], Actions: [{ Type: RuleActionTypes.MoveToFolder, FolderId: not null }] };

    public static IReadOnlyList<string> IdsOf(RuleEntry rule) => [.. rule.Conditions.SelectMany(condition => condition.Values ?? []).Distinct(StringComparer.Ordinal)];

    /// <summary>Without the brackets, as the header may be folded around them.</summary>
    public static IEnumerable<string> Clean(IEnumerable<string> ids) =>
        ids.Select(id => id.Trim().Trim('<', '>')).Where(id => id.Length is > 0 and < LongestId && !id.Any(char.IsWhiteSpace) && !id.Any(char.IsControl));

    /// <returns>Null if nothing is left to ignore.</returns>
    public static RuleEntry? WithIds(RuleEntry rule, IReadOnlyList<string> ids) => ids.Count == 0 ? null : rule with
    {
        Conditions = [.. ids.TakeLast(MostIds).Chunk(MostValues).SelectMany(chunk => _headers.Select(header => new RuleCondition(RuleConditionTypes.Header, Values: chunk, Name: header)))]
    };

    public static RuleEntry CreateIgnoring(string name) => new(name, true, "any", [], [], [new(RuleActionTypes.Delete)], StopProcessing: true);

    public static RuleEntry CreateMoving(string name, string address, Guid folderId) =>
        new(name, true, "all", [new(RuleConditionTypes.From, Addresses: [address])], [], [new(RuleActionTypes.MoveToFolder, folderId)], StopProcessing: true);

    /// <summary>One folder for each sender: the address leaves the other rules of this kind.</summary>
    public static IReadOnlyList<RuleEntry> MoveSender(IReadOnlyList<RuleEntry> rules, string address, Guid folderId, string name)
    {
        var result = new List<RuleEntry>();
        var isPlaced = false;
        foreach (var rule in rules)
        {
            if (!Moves(rule))
            {
                result.Add(rule);
                continue;
            }

            var people = rule.Conditions[0].Addresses!;
            var isHere = people.Contains(address, StringComparer.OrdinalIgnoreCase);
            var isTarget = rule.Actions[0].FolderId == folderId && !isPlaced && (isHere || people.Count < MostValues);
            isPlaced |= isTarget;
            if (isTarget == isHere)
            {
                result.Add(rule);
            }
            else if (isTarget)
            {
                result.Add(With([.. people, address]));
            }
            else if (people.Count > 1)
            {
                result.Add(With([.. people.Where(person => !person.Equals(address, StringComparison.OrdinalIgnoreCase))]));
            }

            RuleEntry With(IReadOnlyList<string> addresses) => rule with { Conditions = [rule.Conditions[0] with { Addresses = addresses }] };
        }

        // Behind what is ignored, and before everything that could file the message elsewhere.
        return isPlaced ? result : [.. result.TakeWhile(Ignores), CreateMoving(name, address, folderId), .. result.SkipWhile(Ignores)];
    }
}
