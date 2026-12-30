namespace Cowlook.Contracts;

public sealed record GeneralSettingsPatch(string? Language = null, bool? DesktopNotifications = null, string? TimeFormat = null, string? DateFormat = null, string? TimeZone = null, bool? Shortcuts = null, bool? MailNotices = null,
    bool? ReminderWindow = null, bool? NoticeSound = null, string? StartPage = null, string? KeyScheme = null, string? PeopleOrder = null);
