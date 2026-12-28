namespace Cowlook.Core.Repositories;

/// <param name="Key">Empty for a single item or a series, otherwise the original start of the occurrence that differs.</param>
/// <param name="SearchText">Everything of an event somebody may look for, folded. Null for a task, which has it in its summary.</param>
public sealed record IndexedItemDto(string Key, ItemSummaryDto Summary, string? SearchText = null);
