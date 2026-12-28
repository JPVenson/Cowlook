namespace Cowlook.Contracts;

/// <param name="QueryState">Two answers with the same value agree on every position.</param>
/// <param name="Total">Rows of the whole list.</param>
/// <param name="Position">Index of the first row of this answer.</param>
/// <param name="AnchorFound">False if the anchor is not in the list any more. The part then starts at the position asked for.</param>
/// <param name="Groups">Groups of the whole list, or null.</param>
/// <param name="WasBodySearched">Whether the mail server has looked into the messages. False too if it could not or took too long.</param>
/// <param name="IsComplete">Whether everything the mail server has is in the list.</param>
public sealed record MessageWindow(
    string QueryState, int Total, int Position, bool AnchorFound, IReadOnlyList<MessageRow> Items, IReadOnlyList<MessageGroup>? Groups, bool IsComplete,
    bool WasBodySearched = false);
