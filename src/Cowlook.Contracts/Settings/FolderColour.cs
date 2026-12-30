namespace Cowlook.Contracts;

/// <summary>A folder with a colour, so that it is found sooner.</summary>
/// <param name="Colour">One of <see cref="Names"/>.</param>
public sealed record FolderColour(Guid FolderId, string Colour)
{
    /// <summary>Of the colours calendars have, those that can be told apart as a small picture.</summary>
    public static readonly IReadOnlyList<string> Names = ["red", "orange", "yellow", "green", "teal", "blue", "purple", "magenta", "brown"];
}
