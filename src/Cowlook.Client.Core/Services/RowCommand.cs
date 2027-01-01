using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>A command on one row of the list, by a button or with a finger.</summary>
/// <param name="Name">What it does to this row. Out of the choice <c>read</c> comes <c>read</c> or <c>unread</c>.</param>
/// <param name="Label">The key of its text.</param>
/// <param name="Action">Nothing for what has to ask first.</param>
public sealed record RowCommand(string Name, string Label, string Icon, MessageAction? Action)
{
    /// <param name="choice">One of <see cref="ActionSettings.SwipeChoices"/>, which has all of <see cref="ActionSettings.RowChoices"/>.</param>
    /// <returns>Nothing if nothing is chosen.</returns>
    public static RowCommand? For(string choice, bool isUnread, bool isFlagged, bool isPinned) => choice switch
    {
        "read" => Of(isUnread ? "read" : "unread"),
        "flag" => Of(isFlagged ? "unflag" : "flag"),
        "pin" => Of(isPinned ? "unpin" : "pin"),
        _ => Of(choice)
    };

    /// <summary>Everything a choice can become, whatever the state of the row.</summary>
    public static IEnumerable<RowCommand> AllOf(string choice) =>
        new[] { For(choice, true, true, true), For(choice, false, false, false) }.OfType<RowCommand>().Distinct();

    public static RowCommand? Of(string name) => name switch
    {
        "read" => new(name, "MarkRead", "mail", new("setRead", true)),
        "unread" => new(name, "MarkUnread", "mail", new("setRead", false)),
        "flag" => new(name, "Flag", "flag", new("setFlagged", true)),
        "unflag" => new(name, "Unflag", "flag", new("setFlagged", false)),
        "pin" => new(name, "Pin", "pin", new("setPinned", true)),
        "unpin" => new(name, "Unpin", "pin", new("setPinned", false)),
        "archive" => new(name, "Archive", "archive", new("archive")),
        "trash" => new(name, "Delete", "trash", new("delete")),
        "move" => new(name, "MoveTo", "move", null),
        _ => null
    };
}
