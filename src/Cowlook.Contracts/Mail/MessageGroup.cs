namespace Cowlook.Contracts;

/// <param name="Key">
/// One of <c>pinned</c>, <c>today</c>, <c>yesterday</c>, <c>thisWeek</c>, <c>lastWeek</c>, <c>thisMonth</c>, <c>lastMonth</c>, or
/// <c>month:yyyy-MM</c>.
/// </param>
/// <param name="Position">Index of its first row.</param>
public sealed record MessageGroup(string Key, int Position, int Count);
