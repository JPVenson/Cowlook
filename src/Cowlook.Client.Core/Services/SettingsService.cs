using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class SettingsService(ISettingsRepository repository, ClientSession session) : ISettingsService
{
    // Shown until the bootstrap call has answered.
    private ViewSettings _values = new(new("system"), new("auto"),
        new(new("cozy", "senderImage", PreviewLines: 1, SenderFirst: true, "auto"), new("right"), new(5, AlwaysShowBcc: false, RemindOfAttachments: true), new([], [], []),
            new("immediately", "next"), new(0, 0, 0), [], ActionSettings.Default),
        new("auto", ["monday", "tuesday", "wednesday", "thursday", "friday"], new("08:00", "17:00"), 30, 15, ShowDeclined: false, ShowWeekNumbers: false), new());
    private string? _etag;
    private Task _saving = Task.CompletedTask;
    private int _waiting, _changes;

    /// <summary>What the server has said while later changes were waiting. It does not know them yet, and must not hide them.</summary>
    private SettingsDocument? _answer;

    public event Action? Changed;

    public string Theme => _values.Appearance.Theme;
    public string Accent => _values.Appearance.Accent;
    public bool LightReadingPane => _values.Appearance.LightReadingPane;
    public int MessageZoom => _values.Appearance.MessageZoom;
    public bool NoticeSound => _values.General.NoticeSound;
    public IReadOnlyList<FolderColour> FolderColours => _values.Mail.Folders.Colours ?? [];
    public IReadOnlyList<FavouritePerson> FavouritePeople => _values.Mail.Folders.People ?? [];

    public bool IsFavourite(string? address) => FavouritePeople.Any(person => person.Address.Equals(address, StringComparison.OrdinalIgnoreCase));

    public Task ToggleFavouriteAsync(FavouritePerson person) => IsFavourite(person.Address)
        ? SetFavouritePeopleAsync([.. FavouritePeople.Where(other => !other.Address.Equals(person.Address, StringComparison.OrdinalIgnoreCase))])
        : FavouritePeople.Count >= FavouritePerson.MaxCount ? Task.CompletedTask : SetFavouritePeopleAsync([.. FavouritePeople, person]);

    public Task SetFavouritePeopleAsync(IReadOnlyList<FavouritePerson> value) => SaveFoldersAsync(new(People: value));
    public IReadOnlyList<string> FavouriteCategories => _values.Mail.Folders.Categories ?? [];

    public Task ToggleFavouriteCategoryAsync(string keyword) => FavouriteCategories.Contains(keyword)
        ? SetFavouriteCategoriesAsync([.. FavouriteCategories.Where(other => other != keyword)])
        : FavouriteCategories.Count >= Category.MaxFavourites ? Task.CompletedTask : SetFavouriteCategoriesAsync([.. FavouriteCategories, keyword]);

    public Task SetFavouriteCategoriesAsync(IReadOnlyList<string> value) => SaveFoldersAsync(new(Categories: value));
    public IReadOnlyList<FolderSort> FolderOrders => _values.ViewState.Mail?.Orders ?? [];
    public string TimeFormat => _values.General.TimeFormat;
    public string DateFormat => _values.General.DateFormat;
    public string TimeZone => _values.General.TimeZone;
    public bool Shortcuts => _values.General.Shortcuts;
    public bool MailNotices => _values.General.MailNotices;
    public bool ReminderWindow => _values.General.ReminderWindow;
    public string Language => _values.General.Language;
    public string Density => _values.Mail.List.Density;
    public string LeadingElement => _values.Mail.List.LeadingElement;
    public int PreviewLines => _values.Mail.List.PreviewLines;
    public bool SenderFirst => _values.Mail.List.SenderFirst;
    public string RowLayout => _values.Mail.List.RowLayout;
    public bool Conversations => _values.Mail.List.Conversations;
    public string ReadingPosition => _values.Mail.ReadingPane.Position;
    public bool DesktopNotifications => _values.General.DesktopNotifications;
    public IReadOnlyList<Guid> FavouriteFolders => _values.Mail.Folders.Favourites;
    public IReadOnlyList<SavedSearch> SavedSearches => _values.Mail.Folders.Searches;
    public IReadOnlyList<QuickStep> QuickSteps => _values.Mail.QuickSteps;
    public ActionSettings Actions => _values.Mail.Actions;
    public IReadOnlyList<MessageHighlight> Highlights => _values.Mail.List.Highlights ?? [];
    public IReadOnlyList<Guid> CollapsedFolders => _values.Mail.Folders.Collapsed;
    public string MarkAsRead => _values.Mail.Reading.MarkAsRead;
    public string AfterRemoval => _values.Mail.Reading.AfterRemoval;
    public string Receipts => _values.Mail.Reading.Receipts;
    public LayoutSettings Layout => _values.Mail.Layout;
    public int UndoSeconds => _values.Mail.Compose.UndoSeconds;
    public bool AlwaysShowBcc => _values.Mail.Compose.AlwaysShowBcc;
    public bool SignByDefault => _values.Mail.Compose.SignByDefault;
    public bool HidesSubject => _values.Mail.Compose.HidesSubject;
    public string Font => _values.Mail.Compose.Font;
    public int FontSize => _values.Mail.Compose.FontSize;
    public IReadOnlyList<AccountSignatures> Signatures => _values.Mail.Compose.Signatures ?? [];
    public bool RepliesToAll => _values.Mail.Compose.DefaultReply == "replyAll";
    public string StartPage => _values.General.StartPage;
    public bool SortsByFirstName => _values.General.PeopleOrder == "firstName";
    public bool HasGmailKeys => _values.General.KeyScheme == "gmail";
    public bool DeletesInvitations => _values.Calendar.DeletesInvitations;
    public bool IsOldestFirst => _values.Mail.Reading.Order == "oldestFirst";
    public bool EmptiesTrash => _values.Mail.Reading.EmptiesTrash;
    public bool RemindOfAttachments => _values.Mail.Compose.RemindOfAttachments;
    public bool ShowsAgenda => _values.ViewState.Mail?.ShowsAgenda == true;
    public IReadOnlyList<Guid> MoveTargets => _values.ViewState.Mail?.MoveTargets ?? [];
    public string DefaultFormat => _values.Mail.Compose.DefaultFormat;
    public CalendarPreferences Calendar { get; private set; } = CalendarPreferences.Default;
    public bool IsSaving { get; private set; }
    public bool HasWriteError { get; private set; }

    public void Show(SettingsDocument document)
    {
        (_values, _etag) = (document.Values, document.Etag);
        Calendar = CalendarPreferences.From(_values.Calendar, _values.ViewState.Calendar);
    }

    public Task SetThemeAsync(string value) => SaveAsync(new(Appearance: new(Theme: value)));
    public Task SetAccentAsync(string value) => SaveAsync(new(Appearance: new(Accent: value)));
    public Task SetMessageZoomAsync(int value) => SaveAsync(new(Appearance: new(MessageZoom: value)));

    public Task SetFolderColourAsync(Guid folderId, string? colour) =>
        SaveFoldersAsync(new(Colours: [.. FolderColours.Where(entry => entry.FolderId != folderId), .. colour is null ? Array.Empty<FolderColour>() : [new(folderId, colour)]]));

    public Task SetFolderOrderAsync(Guid folderId, string by, bool isDescending)
    {
        // The usual order needs no entry. The folder that was changed longest ago makes room.
        var others = FolderOrders.Where(entry => entry.FolderId != folderId);
        return SaveAsync(new(ViewState: new(Mail: new(Orders: [.. by == "receivedAt" && isDescending ? Array.Empty<FolderSort>() : [new(folderId, by, isDescending)], .. others.Take(FolderSort.MaxCount - 1)]))));
    }

    public ListView ViewOf(Guid? folderId) => FolderOrders.FirstOrDefault(entry => entry.FolderId == folderId) is { } order ? new(SortBy: order.By, IsDescending: order.IsDescending) : new();

    public Task SetLightReadingPaneAsync(bool value) => SaveAsync(new(Appearance: new(LightReadingPane: value)));
    public Task SetTimeFormatAsync(string value) => SaveAsync(new(General: new(TimeFormat: value)));
    public Task SetGeneralAsync(GeneralSettingsPatch value) => SaveAsync(new(General: value));
    public Task SetLanguageAsync(string value) => SaveAsync(new(General: new(Language: value)));
    public Task SetReadingPositionAsync(string value) => SaveAsync(new(Mail: new(ReadingPane: new(value))));
    public Task SetDesktopNotificationsAsync(bool value) => SaveAsync(new(General: new(DesktopNotifications: value)));
    public Task SetSavedSearchesAsync(IReadOnlyList<SavedSearch> value) => SaveFoldersAsync(new(Searches: value));
    public Task SetHighlightsAsync(IReadOnlyList<MessageHighlight> value) => SaveListAsync(new(Highlights: value));

    public Task SetQuickStepsAsync(IReadOnlyList<QuickStep> value)
    {
        // Shown at once, like the folders.
        _values = _values with { Mail = _values.Mail with { QuickSteps = value } };
        Changed?.Invoke();
        return SaveAsync(new(Mail: new(QuickSteps: value)));
    }

    public Task SetActionsAsync(ActionSettingsPatch value)
    {
        _values = _values with { Mail = _values.Mail with { Actions = new(value.Row ?? Actions.Row, value.Bar ?? Actions.Bar, value.Message ?? Actions.Message, value.SwipeLeft ?? Actions.SwipeLeft, value.SwipeRight ?? Actions.SwipeRight) } };
        Changed?.Invoke();
        return SaveAsync(new(Mail: new(Actions: value)));
    }

    public Task SetFavouriteFoldersAsync(IReadOnlyList<Guid> value) => SaveFoldersAsync(new(Favourites: value));
    public Task SetCollapsedFoldersAsync(IReadOnlyList<Guid> value) => SaveFoldersAsync(new(Collapsed: value));
    public Task SetMarkAsReadAsync(string value) => SaveAsync(new(Mail: new(Reading: new(MarkAsRead: value))));
    public Task SetAfterRemovalAsync(string value) => SaveAsync(new(Mail: new(Reading: new(AfterRemoval: value))));
    public Task SetReceiptsAsync(string value) => SaveAsync(new(Mail: new(Reading: new(Receipts: value))));
    public Task SetLayoutAsync(LayoutSettingsPatch value) => SaveAsync(new(Mail: new(Layout: value)));
    public Task SetUndoSecondsAsync(int value) => SaveComposeAsync(new(UndoSeconds: value));
    public Task SetAlwaysShowBccAsync(bool value) => SaveComposeAsync(new(AlwaysShowBcc: value));

    public Task SetSignByDefaultAsync(bool value) => SaveComposeAsync(new(SignByDefault: value));

    public Task SetHidesSubjectAsync(bool value) => SaveComposeAsync(new(HidesSubject: value));

    public Task SetSignaturesAsync(AccountSignatures value)
    {
        // Shown at once. Both choices are stored together, and the second one must not bring back the old first one.
        _values = _values with { Mail = _values.Mail with { Compose = _values.Mail.Compose with { Signatures = [value, .. Signatures.Where(entry => entry.AccountId != value.AccountId).Take(AccountSignatures.MaxCount - 1)] } } };
        Changed?.Invoke();
        return SaveComposeAsync(new(Signatures: Signatures));
    }

    public Task SetRepliesToAllAsync(bool value) => SaveComposeAsync(new(DefaultReply: value ? "replyAll" : "reply"));

    public Task SetFontAsync(string? font = null, int? size = null) => SaveComposeAsync(new(Font: font, FontSize: size));

    public Task SetReadingAsync(ReadingSettingsPatch patch) => SaveAsync(new(Mail: new(Reading: patch)));
    public Task SetRemindOfAttachmentsAsync(bool value) => SaveComposeAsync(new(RemindOfAttachments: value));
    public Task SetShowsAgendaAsync(bool value) => SaveAsync(new(ViewState: new(Mail: new(value))));
    public Task SetMoveTargetsAsync(IReadOnlyList<Guid> value) => SaveAsync(new(ViewState: new(Mail: new(MoveTargets: value))));
    public Task SetDefaultFormatAsync(string value) => SaveComposeAsync(new(DefaultFormat: value));
    public Task SetDensityAsync(string value) => SaveListAsync(new(Density: value));
    public Task SetLeadingElementAsync(string value) => SaveListAsync(new(LeadingElement: value));
    public Task SetPreviewLinesAsync(int value) => SaveListAsync(new(PreviewLines: value));
    public Task SetSenderFirstAsync(bool value) => SaveListAsync(new(SenderFirst: value));
    public Task SetRowLayoutAsync(string value) => SaveListAsync(new(RowLayout: value));

    public Task SetCalendarAsync(CalendarSettingsPatch? settings, CalendarViewState? view = null) =>
        SaveAsync(new(Calendar: settings, ViewState: view is null ? null : new(view)));

    public Task SetConversationsAsync(bool value) => SaveListAsync(new(Conversations: value));

    public async Task ReloadAsync()
    {
        try
        {
            if (_waiting > 0)
            {
                return;
            }

            // The answer to a change made meanwhile is newer than this one, and says everything as well.
            var changes = _changes;
            var document = await repository.GetAsync(session.Lifetime);
            if (changes == _changes && document.Etag != _etag)
            {
                Show(document);
                Changed?.Invoke();
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // What is on the screen still works. The next change asks again.
            session.EndIfRefused(exception);
        }
    }

    private async Task SaveFoldersAsync(FolderSettingsPatch folders)
    {
        // Shown at once. If it cannot be saved, the next start shows the old state, which does no harm.
        _values = _values with { Mail = _values.Mail with { Folders = new(folders.Favourites ?? FavouriteFolders, folders.Collapsed ?? CollapsedFolders, folders.Searches ?? SavedSearches, folders.Colours ?? FolderColours, folders.People ?? FavouritePeople,
            folders.Categories ?? FavouriteCategories) } };
        Changed?.Invoke();
        await SaveAsync(new(Mail: new(Folders: folders)));
    }

    private Task SaveComposeAsync(ComposeSettingsPatch compose) => SaveAsync(new(Mail: new(Compose: compose)));

    private Task SaveListAsync(ListSettingsPatch list) => SaveAsync(new(Mail: new(list)));

    /// <summary>One after the other. A change that came during another one would otherwise be on the screen and nowhere else.</summary>
    private Task SaveAsync(ViewSettingsPatch patch)
    {
        _waiting++;
        _changes++;
        return _saving = SaveAsync(patch, _saving);
    }

    private async Task SaveAsync(ViewSettingsPatch patch, Task previous)
    {
        await previous;
        IsSaving = true;
        HasWriteError = false;
        try
        {
            _answer = await repository.SaveAsync(patch, session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasWriteError = true;
            session.EndIfRefused(exception);
        }
        finally
        {
            IsSaving = false;
            _waiting--;
        }

        if (_waiting == 0 && _answer is { } answer)
        {
            _answer = null;
            Show(answer);
            Changed?.Invoke();
        }
    }
}
