using System.Text.Json.Serialization;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Rules;

/// <summary>Stores a copy in a folder. The message itself goes on.</summary>
/// <param name="FolderPath">
/// Name of the folder at the mail server. The server sets it from <see cref="FilterContext.Folders"/>; what a caller sends is ignored.
/// </param>
public sealed record CopyToFolderAction(
    [property: JsonConverter(typeof(FolderIdJsonConverter))] FolderId FolderId,
    string? FolderPath = null) : RuleAction
{
    [JsonIgnore]
    public override string Kind => RuleActionKinds.CopyToFolder;
}
