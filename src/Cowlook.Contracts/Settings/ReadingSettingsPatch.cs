namespace Cowlook.Contracts;

public sealed record ReadingSettingsPatch(string? MarkAsRead = null, string? AfterRemoval = null, string? Receipts = null, string? Order = null, bool? EmptiesTrash = null);
