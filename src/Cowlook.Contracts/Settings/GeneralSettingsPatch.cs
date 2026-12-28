namespace Cowlook.Contracts;

public sealed record GeneralSettingsPatch(string? Language = null, bool? DesktopNotifications = null, string? TimeFormat = null);
