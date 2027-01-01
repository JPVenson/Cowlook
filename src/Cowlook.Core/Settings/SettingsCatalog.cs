using Cowlook.Contracts;

namespace Cowlook.Core.Settings;

/// <summary>Every setting this build knows. A new setting is one line here and one member in the contract.</summary>
public static class SettingsCatalog
{
    public const string Theme = "appearance.theme";
    public const string Accent = "appearance.accent";
    public const string DefaultAccent = "blue";
    public const string LightReadingPane = "appearance.lightReadingPane";
    public const string Language = "general.language";
    public const string TimeFormat = "general.timeFormat";
    public const string DateFormat = "general.dateFormat";
    public const string TimeZone = "general.timeZone";
    public const string Shortcuts = "general.shortcuts";
    public const string MailNotices = "general.mailNotices";
    public const string ReminderWindow = "general.reminderWindow";
    public const string Density = "mail.list.density";
    public const string LeadingElement = "mail.list.leadingElement";
    public const string PreviewLines = "mail.list.previewLines";
    public const string SenderFirst = "mail.list.senderFirst";
    public const string RowLayout = "mail.list.rowLayout";
    public const string Conversations = "mail.list.conversations";
    public const string Highlights = "mail.list.highlights";
    public const string ReadingPanePosition = "mail.readingPane.position";
    public const string FavouriteFolders = "mail.folders.favourites";
    public const string CollapsedFolders = "mail.folders.collapsed";
    public const string SavedSearches = "mail.folders.searches";
    public const string QuickSteps = "mail.quickSteps";
    public const string RowActions = "mail.actions.row";
    public const string BarActions = "mail.actions.bar";
    public const string MessageActions = "mail.actions.message";
    public const string SwipeLeft = "mail.actions.swipeLeft";
    public const string SwipeRight = "mail.actions.swipeRight";
    public const string MarkAsRead = "mail.reading.markAsRead";
    public const string AfterRemoval = "mail.reading.afterRemoval";
    public const string Receipts = "mail.reading.receipts";
    public const string ReadingOrder = "mail.reading.order";
    public const string EmptiesTrash = "mail.reading.emptiesTrash";
    public const string FolderWidth = "mail.layout.folderWidth";
    public const string ListWidth = "mail.layout.listWidth";
    public const string ListHeight = "mail.layout.listHeight";
    public const string DesktopNotifications = "general.desktopNotifications";
    public const string UndoSeconds = "mail.compose.undoSeconds";
    public const string AlwaysShowBcc = "mail.compose.alwaysShowBcc";
    public const string SignByDefault = "mail.compose.signByDefault";
    public const string HidesSubject = "mail.compose.hidesSubject";
    public const string AccountSignatures = "mail.compose.signatures";
    public const string Font = "mail.compose.font";
    public const string FontSize = "mail.compose.fontSize";
    public const string RemindOfAttachments = "mail.compose.remindOfAttachments";
    public const string DefaultFormat = "mail.compose.defaultFormat";
    public const string DefaultReply = "mail.compose.defaultReply";
    public const string StartPage = "general.startPage";
    public const string KeyScheme = "general.keyScheme";
    public const string PeopleOrder = "general.peopleOrder";
    public const string DeletesInvitations = "calendar.deletesInvitations";
    public const string FirstDayOfWeek = "calendar.firstDayOfWeek";
    public const string WorkDays = "calendar.workDays";
    public const string WorkStart = "calendar.workingHours.start";
    public const string WorkEnd = "calendar.workingHours.end";
    public const string HoursByDay = "calendar.hoursByDay";
    public const string SecondTimeZone = "calendar.secondTimeZone";
    public const string DefaultDuration = "calendar.defaultDurationMinutes";
    public const string Shorten = "calendar.shorten";
    public const string ShortenShort = "calendar.shortenShort";
    public const string ShortenLong = "calendar.shortenLong";
    public const string TimeScale = "calendar.timeScaleMinutes";
    public const string DefaultReminder = "calendar.defaultReminderMinutes";
    public const string ShowDeclined = "calendar.showDeclined";
    public const string ShowWeekNumbers = "calendar.showWeekNumbers";
    public const string MeetingUrl = "calendar.meetingUrl";
    public const string ShowsAgenda = "viewState.mail.showsAgenda";
    public const string FolderOrders = "viewState.mail.orders";
    public const string FolderColours = "mail.folders.colours";
    public const string FavouritePeople = "mail.folders.people";
    public const string FavouriteCategories = "mail.folders.categories";
    public const string MessageZoom = "appearance.messageZoom";
    public const string NoticeSound = "general.noticeSound";
    public const string MoveTargets = "viewState.mail.moveTargets";
    public const string CalendarView = "viewState.calendar.view";
    public const string WebCalendarNoticeSeen = "viewState.calendar.webCalendarNoticeSeen";
    public const string CalendarDayCount = "viewState.calendar.dayCount";
    public const string CalendarIsSplit = "viewState.calendar.isSplit";

    internal static readonly IReadOnlyDictionary<string, SettingDefinition> Definitions = new[]
    {
        SettingDefinition.Choice(Theme, "system", "light", "dark"),
        SettingDefinition.Choice(Accent, DefaultAccent, "teal", "green", "purple", "red", "orange", "graphite", UiInfo.OrganisationAccent),
        SettingDefinition.Boolean(LightReadingPane, fallback: false),
        SettingDefinition.Choice(TimeFormat, "auto", "24h", "12h"),
        SettingDefinition.Choice(DateFormat, "auto", "iso", "dmyDots", "dmySlashes", "mdySlashes"),
        SettingDefinition.Zone(TimeZone),
        SettingDefinition.Boolean(Shortcuts, fallback: true),
        SettingDefinition.Boolean(MailNotices, fallback: true),
        SettingDefinition.Boolean(ReminderWindow, fallback: true),
        SettingDefinition.Choice(Language, "auto", "en", "de"),
        SettingDefinition.Choice(Density, "cozy", "roomy", "compact"),
        SettingDefinition.Choice(LeadingElement, "senderImage", "checkbox", "none"),
        SettingDefinition.Integer(PreviewLines, fallback: 1, minimum: -1, maximum: 2),
        SettingDefinition.Boolean(SenderFirst, fallback: true),
        SettingDefinition.Choice(RowLayout, "auto", "multiRow"),
        SettingDefinition.Boolean(Conversations, fallback: true),
        SettingDefinition.Highlights(Highlights, MessageHighlight.MaxCount),
        SettingDefinition.Choice(ReadingPanePosition, "right", "bottom", "hidden"),
        SettingDefinition.Ids(FavouriteFolders, FolderSettings.MaxFavourites),
        SettingDefinition.Ids(CollapsedFolders, maximum: 500),
        SettingDefinition.Searches(SavedSearches, SavedSearch.MaxCount),
        SettingDefinition.Steps(QuickSteps, QuickStep.MaxCount),
        SettingDefinition.Part(RowActions, ActionSettings.RowChoices, ActionSettings.Default.Row),
        SettingDefinition.Part(BarActions, ActionSettings.BarChoices, ActionSettings.Default.Bar),
        SettingDefinition.Part(MessageActions, ActionSettings.MessageChoices, ActionSettings.Default.Message),
        SettingDefinition.Choice(SwipeLeft, [ActionSettings.Default.SwipeLeft, .. ActionSettings.SwipeChoices]),
        SettingDefinition.Choice(SwipeRight, [ActionSettings.Default.SwipeRight, .. ActionSettings.SwipeChoices]),
        SettingDefinition.Choice(MarkAsRead, "immediately", "delayed", "never"),
        SettingDefinition.Choice(AfterRemoval, "next", "previous", "list"),
        SettingDefinition.Choice(Receipts, "ask", "always", "never"),
        SettingDefinition.Choice(ReadingOrder, "newestFirst", "oldestFirst"),
        SettingDefinition.Boolean(EmptiesTrash, fallback: false),
        SettingDefinition.Integer(FolderWidth, fallback: 0, minimum: 0, maximum: 600),
        SettingDefinition.Integer(ListWidth, fallback: 0, minimum: 0, maximum: 1200),
        SettingDefinition.Integer(ListHeight, fallback: 0, minimum: 0, maximum: 2000),
        SettingDefinition.Boolean(DesktopNotifications, fallback: false),
        SettingDefinition.Integer(UndoSeconds, fallback: 5, minimum: 0, maximum: 30),
        SettingDefinition.Boolean(AlwaysShowBcc, fallback: false),
        SettingDefinition.Boolean(SignByDefault, fallback: false),
        SettingDefinition.Boolean(HidesSubject, fallback: true),
        SettingDefinition.Signatures(AccountSignatures, Contracts.AccountSignatures.MaxCount),
        SettingDefinition.Choice(Font, "", "sans", "serif", "mono"),
        SettingDefinition.Number(FontSize, 0, 9, 10, 11, 12, 14, 16, 18),
        SettingDefinition.Boolean(RemindOfAttachments, fallback: true),
        SettingDefinition.Choice(DefaultFormat, "html", "plainText"),
        SettingDefinition.Choice(DefaultReply, "reply", "replyAll"),
        SettingDefinition.Choice(StartPage, "mail", "calendar", "people", "tasks"),
        SettingDefinition.Choice(KeyScheme, "outlook", "gmail"),
        SettingDefinition.Choice(PeopleOrder, "lastName", "firstName"),
        SettingDefinition.Boolean(DeletesInvitations, fallback: false),
        SettingDefinition.Choice(FirstDayOfWeek, ["auto", .. SettingDefinition.Weekdays]),
        SettingDefinition.Part(WorkDays, SettingDefinition.Weekdays, SettingDefinition.Weekdays[..5], minimum: 1),
        SettingDefinition.Time(WorkStart, "08:00"),
        SettingDefinition.Time(WorkEnd, "17:00"),
        SettingDefinition.Hours(HoursByDay),
        SettingDefinition.OtherZone(SecondTimeZone),
        SettingDefinition.Number(DefaultDuration, 30, 15, 45, 60, 90, 120),
        SettingDefinition.Choice(Shorten, "none", "endEarly", "startLate"),
        SettingDefinition.Number(ShortenShort, 5, 8, 10, 15),
        SettingDefinition.Number(ShortenLong, 10, 5, 15, 20, 30),
        SettingDefinition.Number(TimeScale, 30, 60, 15, 10, 6, 5),
        SettingDefinition.Integer(DefaultReminder, fallback: 15, minimum: -1, maximum: 10_080),
        SettingDefinition.Boolean(ShowDeclined, fallback: false),
        SettingDefinition.Boolean(ShowWeekNumbers, fallback: false),
        SettingDefinition.WebAddress(MeetingUrl),
        SettingDefinition.Boolean(ShowsAgenda, fallback: false),
        SettingDefinition.Ids(MoveTargets, maximum: 5),
        SettingDefinition.Orders(FolderOrders, FolderSort.MaxCount),
        SettingDefinition.Colours(FolderColours, maximum: 200),
        SettingDefinition.People(FavouritePeople, FavouritePerson.MaxCount),
        SettingDefinition.Keywords(FavouriteCategories, Category.MaxFavourites),
        SettingDefinition.Number(MessageZoom, 100, 115, 130, 150),
        SettingDefinition.Boolean(NoticeSound, fallback: false),
        SettingDefinition.Choice(CalendarView, "week", "day", "workWeek", "month", "agenda"),
        SettingDefinition.Boolean(WebCalendarNoticeSeen, fallback: false),
        SettingDefinition.Integer(CalendarDayCount, fallback: 1, minimum: 1, maximum: 7),
        SettingDefinition.Boolean(CalendarIsSplit, fallback: false)
    }.ToDictionary(definition => definition.Key, StringComparer.Ordinal);

    /// <summary>The user's choice, or the shipped default.</summary>
    public static string Effective(IReadOnlyDictionary<string, string> explicitValues, string key) =>
        explicitValues.TryGetValue(key, out var value) ? value : Definitions[key].Default;
}
