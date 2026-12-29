using System.Text.Json.Serialization;

namespace Cowlook.Contracts;

/// <summary>A colour for messages in the list that have something in common. Everything that is given has to hold.</summary>
/// <param name="Color">One of <see cref="Colors"/>.</param>
/// <param name="From">A part of the name or address of the sender.</param>
/// <param name="Subject">A part of the subject.</param>
/// <param name="IsOnlyToMe">Nobody else is among the recipients.</param>
/// <param name="IsImportant">The sender has marked it as important.</param>
public sealed record MessageHighlight(Guid Id, string Color, string? From = null, string? Subject = null, bool IsOnlyToMe = false, bool IsImportant = false)
{
    public const int MaxCount = 30;
    public const int MaxTextLength = 100;

    /// <summary>Those of calendars that can be told apart as text.</summary>
    public static readonly IReadOnlyList<string> Colors = ["red", "orange", "green", "teal", "blue", "purple", "magenta", "brown"];

    /// <summary>Without a condition every message would have the colour.</summary>
    [JsonIgnore]
    public bool IsComplete => Colors.Contains(Color) && (From is null || IsText(From)) && (Subject is null || IsText(Subject)) && (From is not null || Subject is not null || IsOnlyToMe || IsImportant);

    private static bool IsText(string text) => text.Length <= MaxTextLength && !string.IsNullOrWhiteSpace(text);
}
