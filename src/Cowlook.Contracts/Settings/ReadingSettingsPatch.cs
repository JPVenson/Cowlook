namespace Cowlook.Contracts;

public sealed record ReadingSettingsPatch(string? MarkAsRead = null, string? AfterRemoval = null);
