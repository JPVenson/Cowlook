using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What quick steps consist of, and what becomes of one when it is used.</summary>
public static class QuickSteps
{
    /// <summary>The first ones have a key of their own.</summary>
    public const int WithKeys = 9;

    /// <summary>What somebody can choose, in the order of the list.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["markRead", "markUnread", "flag", "unflag", "pin", "unpin", "categorize", "copy", "move", "archive", "delete", "markJunk"];

    /// <param name="former">What stood there before. Its folder stays if the new kind has one too.</param>
    public static QuickStepAction Create(string kind, QuickStepAction? former = null) => kind switch
    {
        "markRead" or "markUnread" => new("setRead", kind == "markRead"),
        "flag" or "unflag" => new("setFlagged", kind == "flag"),
        "pin" or "unpin" => new("setPinned", kind == "pin"),
        "copy" or "move" => new(kind, FolderId: former?.FolderId),
        _ => new(kind)
    };

    public static string KindOf(QuickStepAction action) => (action.Type, action.Value) switch
    {
        ("setRead", var value) => value == true ? "markRead" : "markUnread",
        ("setFlagged", var value) => value == true ? "flag" : "unflag",
        ("setPinned", var value) => value == true ? "pin" : "unpin",
        var (type, _) => type
    };

    /// <summary>What takes the messages away comes last, because there is nothing left to do with them in this folder.</summary>
    public static IReadOnlyList<QuickStepAction> Order(IEnumerable<QuickStepAction> actions) => [.. actions.OrderBy(action => action.TakesAway)];

    /// <summary>Whether it can be stored: there is something to do, everything is chosen, and the messages go to one place at most.</summary>
    public static bool IsComplete(IReadOnlyList<QuickStepAction> actions) => actions.Count is > 0 and <= QuickStep.MaxActions && actions.All(action => action.IsComplete) && actions.Count(action => action.TakesAway) < 2;

    /// <returns>Null if a folder or a category it names is gone.</returns>
    public static IReadOnlyList<MessageAction>? ToActions(QuickStep step, IReadOnlyList<FolderSummary> folders, IReadOnlyList<Category> categories) =>
        step.Actions.Any(action => (action.FolderId is { } folder && !folders.Any(known => known.Id == folder && known is { IsSelectable: true, CanInsert: true }))
            || (action.Category is { } category && categories.All(known => known.Keyword != category))) ? null
            : [.. step.Actions.Select(action => new MessageAction(action.Type, action.Type == "categorize" ? true : action.Value, action.FolderId, Category: action.Category))];
}
