using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>One line of the message list: the heading of a group, or a row.</summary>
/// <param name="Position">Index of the row in the list, or of the first row of the group.</param>
/// <param name="GroupKey">See <see cref="MessageGroup.Key"/>. Null for a row.</param>
public sealed record ListEntry(int Position, MessageRow? Row, string? GroupKey = null, int GroupCount = 0);
