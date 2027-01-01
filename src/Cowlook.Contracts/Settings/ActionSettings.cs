namespace Cowlook.Contracts;

/// <summary>Which commands stand where. Each list is a part of its choices, in their order, and can be empty.</summary>
/// <param name="Row">On a row of the list, while the pointer is on it. A part of <see cref="RowChoices"/>.</param>
/// <param name="Bar">In the command bar. The others are behind "More actions". A part of <see cref="BarChoices"/>.</param>
/// <param name="Message">Below an open message, beside "Reply". A part of <see cref="MessageChoices"/>.</param>
/// <param name="SwipeLeft">What a row does that a finger pushes to the left. One of <see cref="SwipeChoices"/>.</param>
/// <param name="SwipeRight">The same to the right.</param>
public sealed record ActionSettings(IReadOnlyList<string> Row, IReadOnlyList<string> Bar, IReadOnlyList<string> Message, string SwipeLeft, string SwipeRight)
{
    public static readonly IReadOnlyList<string> RowChoices = ["read", "flag", "pin", "move", "archive", "trash"];
    public static readonly IReadOnlyList<string> BarChoices = ["trash", "archive", "junk", "move", "read", "flag", "pin", "categorize", "quickSteps", "snooze", "sweep"];
    public static readonly IReadOnlyList<string> MessageChoices = ["unread", "trash", "forwardAttached", "task", "event", "window", "print"];
    public static readonly IReadOnlyList<string> SwipeChoices = ["archive", "trash", "read", "flag", "pin", "move", "none"];

    /// <summary>What everybody has who has chosen nothing.</summary>
    public static readonly ActionSettings Default = new(["read", "flag", "archive", "trash"], BarChoices, [], "trash", "archive");
}
