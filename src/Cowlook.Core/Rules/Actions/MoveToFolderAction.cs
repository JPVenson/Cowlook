using System.Text.Json.Serialization;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Rules;

/// <summary>Stores the message in a folder instead of the Inbox.</summary>
/// <param name="FolderPath">
/// Name of the folder at the mail server. The server sets it from <see cref="FilterContext.Folders"/>; what a caller sends is ignored.
/// </param>
public sealed record MoveToFolderAction(
    [property: JsonConverter(typeof(FolderIdJsonConverter))] FolderId FolderId,
    string? FolderPath = null) : RuleAction
{
    [JsonIgnore]
    public override string Kind => RuleActionKinds.MoveToFolder;
}
