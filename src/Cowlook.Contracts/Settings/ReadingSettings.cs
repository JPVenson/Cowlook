namespace Cowlook.Contracts;

/// <param name="MarkAsRead">When an opened message counts as read: <c>immediately</c>, <c>delayed</c> or <c>never</c>.</param>
/// <param name="AfterRemoval">What opens after the open message was deleted or moved: <c>next</c>, <c>previous</c> or <c>list</c>.</param>
/// <param name="Receipts">What happens when a sender asks for a receipt: <c>ask</c>, <c>always</c> or <c>never</c>.</param>
public sealed record ReadingSettings(string MarkAsRead, string AfterRemoval, string Receipts = "ask");
