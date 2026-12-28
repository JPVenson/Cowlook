namespace Cowlook.Contracts;

public sealed record ViewSettings(AppearanceSettings Appearance, GeneralSettings General, MailSettings Mail, CalendarSettings Calendar, ViewState ViewState);
