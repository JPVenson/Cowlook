namespace Cowlook.Contracts;

/// <param name="MarkAsRead">When an opened message counts as read: <c>immediately</c>, <c>delayed</c> or <c>never</c>.</param>
/// <param name="AfterRemoval">What opens after the open message was deleted or moved: <c>next</c>, <c>previous</c> or <c>list</c>.</param>
/// <param name="Receipts">What happens when a sender asks for a receipt: <c>ask</c>, <c>always</c> or <c>never</c>.</param>
/// <param name="Order">Which message of a conversation stands at the top: <c>newestFirst</c> or <c>oldestFirst</c>.</param>
/// <param name="EmptiesTrash">Signing out empties the trash.</param>
public sealed record ReadingSettings(string MarkAsRead, string AfterRemoval, string Receipts = "ask", string Order = "newestFirst", bool EmptiesTrash = false);
