using System.Text.Json.Serialization;

namespace Cowlook.Contracts;

/// <summary>One part of a quick step, with the words of <see cref="MessageAction"/>.</summary>
/// <param name="Type">
/// <c>setRead</c>, <c>setFlagged</c>, <c>setPinned</c> (each with <paramref name="Value"/>), <c>categorize</c> (with <paramref name="Category"/>), <c>copy</c>,
/// <c>move</c> (each with <paramref name="FolderId"/>), <c>archive</c>, <c>delete</c> or <c>markJunk</c>.
/// </param>
/// <param name="Category">Keyword of the label to put on.</param>
public sealed record QuickStepAction(string Type, bool? Value = null, Guid? FolderId = null, string? Category = null)
{
    /// <summary>Whether the messages are not in the folder any more afterwards.</summary>
    [JsonIgnore]
    public bool TakesAway => Type is "move" or "archive" or "delete" or "markJunk";

    /// <summary>Whether it says everything that has to be known to do it.</summary>
    [JsonIgnore]
    public bool IsComplete => Type switch
    {
        "setRead" or "setFlagged" or "setPinned" => Value is not null && FolderId is null && Category is null,
        "categorize" => Value is null && FolderId is null && Category is { Length: > 0 and <= 41 },
        "copy" or "move" => Value is null && FolderId is not null && Category is null,
        "archive" or "delete" or "markJunk" => Value is null && FolderId is null && Category is null,
        _ => false
    };
}
