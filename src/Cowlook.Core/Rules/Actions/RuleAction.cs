using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(MarkAsReadAction), RuleActionKinds.MarkAsRead)]
[JsonDerivedType(typeof(FlagAction), RuleActionKinds.Flag)]
[JsonDerivedType(typeof(CategorizeAction), RuleActionKinds.Categorize)]
[JsonDerivedType(typeof(CopyToFolderAction), RuleActionKinds.CopyToFolder)]
[JsonDerivedType(typeof(RedirectToAction), RuleActionKinds.RedirectTo)]
[JsonDerivedType(typeof(MoveToFolderAction), RuleActionKinds.MoveToFolder)]
[JsonDerivedType(typeof(DeleteAction), RuleActionKinds.Delete)]
[JsonDerivedType(typeof(MarkAsJunkAction), RuleActionKinds.MarkAsJunk)]
public abstract record RuleAction
{
    /// <summary>One of <see cref="RuleActionKinds"/>.</summary>
    [JsonIgnore]
    public abstract string Kind { get; }
}
