using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The view settings. Shows only what the server confirmed.</summary>
public interface ISettingsService
{
    /// <summary>Raised when a setting has changed, here or in another tab or device.</summary>
    event Action? Changed;

    string Theme { get; }

    /// <summary>Name of the colour of the frame.</summary>
    string Accent { get; }

    /// <summary>Messages stand on white even if everything around them is dark.</summary>
    bool LightReadingPane { get; }

    /// <summary><c>auto</c>, <c>24h</c> or <c>12h</c>.</summary>
    string TimeFormat { get; }
    string DateFormat { get; }

    /// <summary><c>auto</c>, or the id of the zone every time is shown in.</summary>
    string TimeZone { get; }

    /// <summary>Whether single keys are commands.</summary>
    bool Shortcuts { get; }
    bool MailNotices { get; }
    bool ReminderWindow { get; }
    string Language { get; }
    string Density { get; }
    string LeadingElement { get; }

    /// <summary>Lines of preview text below the subject. -1 puts the preview behind the subject instead.</summary>
    int PreviewLines { get; }
    bool SenderFirst { get; }

    /// <summary>Stored only. Rows are multi-row until the single-row template exists (after R1).</summary>
    string RowLayout { get; }

    /// <summary>One row for each conversation in the message list.</summary>
    bool Conversations { get; }

    /// <summary><c>right</c>, <c>bottom</c> or <c>hidden</c>, which opens a message in place of the list.</summary>
    string ReadingPosition { get; }

    /// <summary>Whether the browser tells about new mail while cowlook is in the background.</summary>
    bool DesktopNotifications { get; }

    /// <summary>Folders at the top of the pane, in the order of the person.</summary>
    IReadOnlyList<Guid> FavouriteFolders { get; }
    IReadOnlyList<Guid> CollapsedFolders { get; }

    /// <summary>Searches above the folders, in the order of the person.</summary>
    IReadOnlyList<SavedSearch> SavedSearches { get; }

    /// <summary>Colours for messages in the list. The first one that fits counts.</summary>
    IReadOnlyList<MessageHighlight> Highlights { get; }

    /// <summary>Several actions under one name, in the order of the person.</summary>
    IReadOnlyList<QuickStep> QuickSteps { get; }

    /// <summary>Which commands stand where.</summary>
    ActionSettings Actions { get; }

    /// <summary>When an opened message counts as read: <c>immediately</c>, <c>delayed</c> or <c>never</c>.</summary>
    string MarkAsRead { get; }

    /// <summary>What opens after the open message has gone: <c>next</c>, <c>previous</c> or <c>list</c>.</summary>
    string AfterRemoval { get; }

    /// <summary>What happens when a sender asks for a receipt: <c>ask</c>, <c>always</c> or <c>never</c>.</summary>
    string Receipts { get; }

    LayoutSettings Layout { get; }

    /// <summary>How long a message can be stopped after Send. 0 to 30.</summary>
    int UndoSeconds { get; }
    bool AlwaysShowBcc { get; }

    /// <summary>Ask before sending a text that speaks of an attachment and has none.</summary>
    bool RemindOfAttachments { get; }

    /// <summary>Of new messages: <c>html</c> or <c>plainText</c>.</summary>
    string DefaultFormat { get; }

    /// <summary>Whether the next days stand beside mail.</summary>
    bool ShowsAgenda { get; }

    /// <summary>Folders to which messages were moved, the latest first.</summary>
    IReadOnlyList<Guid> MoveTargets { get; }

    /// <summary>How the calendar is shown.</summary>
    CalendarPreferences Calendar { get; }
    bool IsSaving { get; }
    bool HasWriteError { get; }

    /// <summary>Takes over a document that another call has loaded.</summary>
    void Show(SettingsDocument document);

    /// <summary>Reads the settings again.</summary>
    Task ReloadAsync();

    Task SetThemeAsync(string value);
    Task SetAccentAsync(string value);
    /// <summary>Size of the text of messages in percent.</summary>
    int MessageZoom { get; }

    /// <summary>Whether new mail and reminders can be heard.</summary>
    bool NoticeSound { get; }
    IReadOnlyList<FolderColour> FolderColours { get; }

    /// <summary>People who are close at hand, in this order.</summary>
    IReadOnlyList<FavouritePerson> FavouritePeople { get; }

    bool IsFavourite(string? address);

    /// <summary>Adds somebody at the end, or takes them away.</summary>
    Task ToggleFavouriteAsync(FavouritePerson person);

    Task SetFavouritePeopleAsync(IReadOnlyList<FavouritePerson> value);

    /// <summary>Keywords of the categories among the favourites, in this order. A category can be gone.</summary>
    IReadOnlyList<string> FavouriteCategories { get; }

    /// <summary>Adds a category at the end, or takes it away. Nothing happens if there is no more room.</summary>
    Task ToggleFavouriteCategoryAsync(string keyword);

    Task SetFavouriteCategoriesAsync(IReadOnlyList<string> value);
    IReadOnlyList<FolderSort> FolderOrders { get; }
    Task SetMessageZoomAsync(int value);

    /// <param name="colour">Null takes it away.</param>
    Task SetFolderColourAsync(Guid folderId, string? colour);

    /// <summary>Remembers the order somebody has chosen for a folder.</summary>
    Task SetFolderOrderAsync(Guid folderId, string by, bool isDescending);

    /// <summary>A folder as it is shown when somebody opens it, in the order they have chosen for it.</summary>
    ListView ViewOf(Guid? folderId);
    Task SetLightReadingPaneAsync(bool value);
    Task SetTimeFormatAsync(string value);
    Task SetGeneralAsync(GeneralSettingsPatch value);
    Task SetLanguageAsync(string value);
    Task SetDensityAsync(string value);
    Task SetLeadingElementAsync(string value);
    Task SetPreviewLinesAsync(int value);
    Task SetSenderFirstAsync(bool value);
    Task SetRowLayoutAsync(string value);
    Task SetConversationsAsync(bool value);
    Task SetReadingPositionAsync(string value);
    Task SetDesktopNotificationsAsync(bool value);
    Task SetFavouriteFoldersAsync(IReadOnlyList<Guid> value);
    Task SetCollapsedFoldersAsync(IReadOnlyList<Guid> value);
    Task SetSavedSearchesAsync(IReadOnlyList<SavedSearch> value);
    Task SetActionsAsync(ActionSettingsPatch value);
    Task SetQuickStepsAsync(IReadOnlyList<QuickStep> value);
    Task SetHighlightsAsync(IReadOnlyList<MessageHighlight> value);
    Task SetMarkAsReadAsync(string value);
    Task SetAfterRemovalAsync(string value);
    Task SetReceiptsAsync(string value);
    Task SetLayoutAsync(LayoutSettingsPatch value);
    Task SetUndoSecondsAsync(int value);
    Task SetAlwaysShowBccAsync(bool value);

    /// <summary>New messages and answers begin with a signature by the own key.</summary>
    bool SignByDefault { get; }

    Task SetSignByDefaultAsync(bool value);

    /// <summary>Signatures of whole accounts. One that was deleted may still be named.</summary>
    IReadOnlyList<AccountSignatures> Signatures { get; }

    /// <summary>Takes the place of what the account had.</summary>
    Task SetSignaturesAsync(AccountSignatures value);

    /// <summary>How new messages look: <c>sans</c>, <c>serif</c>, <c>mono</c>, or empty for what the recipient's program uses.</summary>
    string Font { get; }

    /// <summary>In points, or 0.</summary>
    int FontSize { get; }

    /// <summary>What is null stays as it is.</summary>
    Task SetFontAsync(string? font = null, int? size = null);

    /// <summary>The usual answer goes to everybody.</summary>
    bool RepliesToAll { get; }

    Task SetRepliesToAllAsync(bool value);

    /// <summary>What opens with cowlook: <c>mail</c>, <c>calendar</c>, <c>people</c> or <c>tasks</c>.</summary>
    string StartPage { get; }

    /// <summary>Contacts are listed by their first names.</summary>
    bool SortsByFirstName { get; }

    /// <summary>The keys of the mail page are those of Gmail and not of Outlook.</summary>
    bool HasGmailKeys { get; }

    /// <summary>An invitation goes to the trash once it is answered.</summary>
    bool DeletesInvitations { get; }

    /// <summary>The oldest message of a conversation stands at the top.</summary>
    bool IsOldestFirst { get; }

    /// <summary>Signing out empties the trash.</summary>
    bool EmptiesTrash { get; }

    Task SetReadingAsync(ReadingSettingsPatch patch);

    /// <summary>Whether the subject of an encrypted message is encrypted as well.</summary>
    bool HidesSubject { get; }

    Task SetHidesSubjectAsync(bool value);
    Task SetRemindOfAttachmentsAsync(bool value);
    Task SetDefaultFormatAsync(string value);
    Task SetShowsAgendaAsync(bool value);
    Task SetMoveTargetsAsync(IReadOnlyList<Guid> value);

    /// <param name="view">What the calendar remembers by itself, or null to leave it.</param>
    Task SetCalendarAsync(CalendarSettingsPatch? settings, CalendarViewState? view = null);
}
