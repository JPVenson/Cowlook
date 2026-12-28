using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Permanent id of a rule. The server assigns it; <c>default</c> marks a rule that has none yet.</summary>
[JsonConverter(typeof(RuleIdJsonConverter))]
public readonly record struct RuleId(Guid Value)
{
    public static RuleId New() => new(Guid.CreateVersion7());
}
