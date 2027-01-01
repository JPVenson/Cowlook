using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Stores the message with a category.</summary>
/// <param name="Category">
/// Keyword of the category (<see cref="FilterText.IsCategory"/>). Its name belongs to the person and can change, and the rule stays the same.
/// </param>
public sealed record CategorizeAction(string Category) : RuleAction
{
    [JsonIgnore]
    public override string Kind => RuleActionKinds.Categorize;
}
