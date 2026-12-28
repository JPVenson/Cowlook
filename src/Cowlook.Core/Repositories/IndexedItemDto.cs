namespace Cowlook.Core.Repositories;

/// <param name="Key">Empty for a single item or a series, otherwise the original start of the occurrence that differs.</param>
public sealed record IndexedItemDto(string Key, ItemSummaryDto Summary);
