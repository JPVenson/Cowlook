namespace Cowlook.Contracts;

/// <param name="TimeFormat"><c>auto</c> as the language has it, <c>24h</c> or <c>12h</c>.</param>
public sealed record GeneralSettings(string Language, bool DesktopNotifications = false, string TimeFormat = "auto");
