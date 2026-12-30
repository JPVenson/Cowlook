namespace Cowlook.Contracts;

/// <param name="Key">
/// One of <c>pinned</c>, <c>today</c>, <c>yesterday</c>, <c>thisWeek</c>, <c>lastWeek</c>, <c>thisMonth</c>, <c>lastMonth</c>, or
/// <c>month:yyyy-MM</c>. In other orders <c>from:</c> with the name of a sender, <c>size:</c> with <c>huge</c>, <c>large</c>, <c>medium</c>, <c>small</c> or
/// <c>tiny</c>, or <c>importance:</c> with <c>high</c>, <c>normal</c> or <c>low</c>.
/// </param>
/// <param name="Position">Index of its first row.</param>
public sealed record MessageGroup(string Key, int Position, int Count);
