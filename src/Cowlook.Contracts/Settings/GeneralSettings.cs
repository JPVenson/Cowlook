namespace Cowlook.Contracts;

/// <param name="TimeFormat"><c>auto</c> as the language has it, <c>24h</c> or <c>12h</c>.</param>
/// <param name="DateFormat"><c>auto</c> as the language has it, <c>iso</c>, <c>dmyDots</c>, <c>dmySlashes</c> or <c>mdySlashes</c>.</param>
/// <param name="TimeZone"><c>auto</c> for the one of the browser, or an IANA id such as <c>Europe/Berlin</c>.</param>
/// <param name="Shortcuts">Whether single keys are commands. Some programs that help people write or speak press keys by themselves.</param>
/// <param name="MailNotices">Whether new mail is announced inside of the window.</param>
/// <param name="ReminderWindow">Whether reminders open a window.</param>
/// <param name="NoticeSound">Whether new mail and reminders can be heard.</param>
/// <param name="PeopleOrder">Which name lists of contacts go by: <c>lastName</c> or <c>firstName</c>.</param>
/// <param name="KeyScheme">Whose single keys the mail page knows: <c>outlook</c> or <c>gmail</c>.</param>
/// <param name="StartPage">What opens with cowlook: <c>mail</c>, <c>calendar</c>, <c>people</c> or <c>tasks</c>.</param>
public sealed record GeneralSettings(
    string Language, bool DesktopNotifications = false, string TimeFormat = "auto", string DateFormat = "auto", string TimeZone = "auto", bool Shortcuts = true, bool MailNotices = true,
    bool ReminderWindow = true, bool NoticeSound = false, string StartPage = "mail", string KeyScheme = "outlook", string PeopleOrder = "lastName");
