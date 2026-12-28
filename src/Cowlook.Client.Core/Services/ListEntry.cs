using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>One line of the message list: the heading of a group, a row, or a message of a conversation that is open in the list.</summary>
/// <param name="Position">Index of the row in the list, or of the first row of the group.</param>
/// <param name="Row">For a message of a conversation, the row it belongs to.</param>
/// <param name="GroupKey">See <see cref="MessageGroup.Key"/>. Null for everything but a heading.</param>
/// <param name="Child">The message below its conversation, or null.</param>
public sealed record ListEntry(int Position, MessageRow? Row, string? GroupKey = null, int GroupCount = 0, MessageSummary? Child = null);
