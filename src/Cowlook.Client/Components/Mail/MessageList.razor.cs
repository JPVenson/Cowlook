using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Mail;

public sealed partial class MessageList : IAsyncDisposable
{
    private static readonly (string Filter, string Key)[] Filters =
        [("all", "All"), ("unread", "Unread"), ("flagged", "Flagged"), ("toMe", "FilterToMe"), ("attachments", "FilterAttachments"), ("invitations", "FilterInvitations")];
    private static readonly (string By, string Key)[] Sorts =
        [("receivedAt", "SortDate"), ("from", "SortFrom"), ("subject", "SortSubject"), ("size", "SortSize"), ("importance", "SortImportance")];

    /// <summary>The server takes no more messages as files of a new one.</summary>
    private const int MostAttached = 50;

    private static readonly (string Answer, string Icon)[] Answers = [("accepted", "check"), ("tentative", "help"), ("declined", "close")];

    /// <summary>How long the list says that an invitation has been answered.</summary>
    private static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(8);

    [Inject] private IFilingService Filing { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private IFilterService Rules { get; set; } = default!;
    [Inject] private IInvitationService Invitations { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private ISelectionService Selection { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [Parameter] public EventCallback<MessageRow> Opened { get; set; }
    [Parameter] public EventCallback<Guid> DragStarted { get; set; }
    [Parameter] public EventCallback DragEnded { get; set; }

    /// <summary>Somebody wants one message of a conversation.</summary>
    [Parameter] public EventCallback<(MessageRow Row, MessageSummary Message)> MessageOpened { get; set; }
    [Parameter] public EventCallback<(MessageSummary Message, MessageAction Action)> ActOnMessage { get; set; }

    /// <summary>Applies to the ticked rows if the row under the pointer is one of them. The page decides which row comes next.</summary>
    [Parameter] public EventCallback<MessageAction> Act { get; set; }

    /// <summary>Applies to one row, whatever is ticked or open.</summary>
    [Parameter] public EventCallback<(Guid RowId, MessageAction Action)> ActOn { get; set; }

    /// <summary>Somebody wants a quick step for one row, or for the ticked or open ones if there is no id.</summary>
    [Parameter] public EventCallback<(Guid? RowId, QuickStep Step)> Run { get; set; }

    /// <summary>Somebody wants to answer or forward a message.</summary>
    [Parameter] public EventCallback<DraftSeed> Write { get; set; }

    [Parameter] public EventCallback<MessageSummary> CreateRule { get; set; }

    /// <summary>The open message is in another folder now.</summary>
    [Parameter] public EventCallback OpenRowLeft { get; set; }

    /// <summary>Somebody wants to find this search in the list of folders from now on.</summary>
    [Parameter] public EventCallback SaveSearch { get; set; }

    private Virtualize<ListEntry>? rows;
    private ElementReference title, host;
    private ScriptModule? module;
    private Guid? shownRow;
    private DotNetObjectReference<MessageList>? reference;
    private OpenMenuState? menu;
    private AnswerNotice? notice;

    /// <summary>
    /// When the youngest message had come that was there when somebody last saw the top of the list, and which ones had come in that second. Then
    /// how many have come since.
    /// </summary>
    private (DateTimeOffset Time, IReadOnlySet<Guid> Messages)? seenUntil;
    private int newer;
    private bool isReadingAgain, isOutdated;
    private (Guid?, ListView, bool) listKey;

    /// <summary>More hits of the same search are no other list.</summary>
    private (Guid?, ListView, bool) KeyOfList => (Mail.Folder?.Id, Mail.View with { IsInBody = false }, Mail.HasConversations);

    private bool ShowsRecipients => Mail.Folder?.Role is "sent" or "drafts";

    /// <summary>The one of the list of folders that is open.</summary>
    private SavedSearch? SavedSearch => Settings.SavedSearches.FirstOrDefault(saved => Mail.View.Shows(saved, Mail.Folder?.Id));

    /// <summary>The category among the favourites that is open.</summary>
    private Category? FavouriteCategory => Mail.View.IsSearch ? Settings.FavouriteCategories.Select(Categories.Find).OfType<Category>().FirstOrDefault(category => Mail.View.Shows(Text.SearchFor(category), Mail.Folder?.Id)) : null;

    /// <summary>What is marked in the rows. Worked out once for each search and not for each row.</summary>
    private IReadOnlyList<string> Hits
    {
        get
        {
            if (hits.Of != Mail.View.Search)
            {
                hits = (Mail.View.Search, SearchHits.WordsOf(Mail.View));
            }

            return hits.Words;
        }
    }

    private (string Of, IReadOnlyList<string> Words) hits = ("", []);

    /// <summary>There is no word for "all inboxes" in a saved search.</summary>
    private bool CanSaveSearch => SavedSearch is null && FavouriteCategory is null && Mail.View is not { IsAllInboxes: true, IsEverywhere: false } && Settings.SavedSearches.Count < Contracts.SavedSearch.MaxCount && Mail.View.ToSearch(Text.IsGerman).Length <= Contracts.SavedSearch.MaxSearchLength;

    /// <summary>Only a first guess. The list measures its rows.</summary>
    private float RowHeight => (Settings.Density, Settings.PreviewLines) switch
    {
        ("compact", _) => 33, ("roomy", > 0) => 98, ("roomy", _) => 78, (_, > 0) => 86, _ => 66
    };

    /// <summary>What the signs beside a row that is pushed can say.</summary>
    private IEnumerable<RowCommand> SwipeCommands => RowCommand.AllOf(Settings.Actions.SwipeLeft).Concat(RowCommand.AllOf(Settings.Actions.SwipeRight)).DistinctBy(command => command.Name);

    private IReadOnlyList<MenuItem> FilterItems =>
        [.. Filters.Select(entry => new MenuItem($"mail.filter.{entry.Filter}", Text[entry.Key], () => FilterAsync(entry.Filter), IsChecked: Mail.View.Filter == entry.Filter)),
        .. Categories.Items.Select((category, index) => new MenuItem("mail.filter.category", Text.CategoryName(category), () => Mail.ShowAsync(Mail.View with { Category = Mail.View.Category == category.Keyword ? null : category.Keyword }),
            IsChecked: Mail.View.Category == category.Keyword, StartsGroup: index == 0, Colour: category.Color))];

    private IReadOnlyList<MenuItem> SortItems =>
    [
        .. Sorts.Select(entry => new MenuItem($"mail.sort.{entry.By}", Text[entry.Key], () => SortAsync(entry.By, isDescending: entry.By is not ("from" or "subject")), IsChecked: Mail.View.SortBy == entry.By)),
        new("mail.sort.descending", Text["SortNewest"], () => SortAsync(Mail.View.SortBy, true), IsChecked: Mail.View.IsDescending, StartsGroup: true),
        new("mail.sort.ascending", Text["SortOldest"], () => SortAsync(Mail.View.SortBy, false), IsChecked: !Mail.View.IsDescending),
        new("mail.conversations", Text["ShowConversations"], () => ToggleConversationsAsync(!Settings.Conversations), IsChecked: Settings.Conversations, StartsGroup: true)
    ];

    /// <summary>
    /// The folder keeps the order. What somebody searched for does not. Names begin with A, everything else with the newest, largest or most
    /// important.
    /// </summary>
    private async Task SortAsync(string by, bool isDescending)
    {
        await Mail.ShowAsync(Mail.View with { SortBy = by, IsDescending = isDescending });
        if (Mail is { Folder: { } folder, View: { IsSearch: false, IsAllInboxes: false } })
        {
            await Settings.SetFolderOrderAsync(folder.Id, by, isDescending);
        }
    }

    /// <summary>A draft that is in no folder.</summary>
    [Parameter] public EventCallback<Guid> DraftOpened { get; set; }

    public ValueTask FocusTitleAsync() => title.FocusAsync();

    /// <summary>Ctrl and A inside of the list. Elsewhere it means the text, as everywhere.</summary>
    [JSInvokable]
    public void SelectAll() => Selection.SelectAll();

    /// <summary>Whoever has scrolled to the top has seen what is new.</summary>
    [JSInvokable]
    public void ReachTop()
    {
        (newer, seenUntil) = (0, YoungestOf(Mail.LoadedRows));
        StateHasChanged();
    }

    /// <summary>A finger has pushed a row far enough. It does what the button on that row does.</summary>
    /// <param name="name">What the sign beside the row has said, even if the row has changed since.</param>
    [JSInvokable]
    public Task SwipeAsync(Guid rowId, string name) =>
        Mail.FindRow(rowId) is not { } row || RowCommand.Of(name) is not { } command ? Task.CompletedTask
        : command.Action is { } action ? ActOn.InvokeAsync((rowId, action)) : MoveAsync(row);

    /// <summary>The row, or the title if it is not there any more.</summary>
    public async ValueTask FocusRowAsync(Guid rowId)
    {
        module ??= new(Script, "./Components/Mail/MessageList.razor.js");
        await module.RunAsync("focusRow", host, rowId);
    }

    public async ValueTask DisposeAsync()
    {
        Mail.Changed -= Refresh;
        Mail.ListChanged -= ReadAgain;
        Reading.Changed -= Refresh;
        Selection.Changed -= Refresh;
        Categories.Changed -= Refresh;
        reference?.Dispose();
        if (module is not null)
        {
            await module.DisposeAsync();
        }
    }

    protected override void OnInitialized()
    {
        Mail.Changed += Refresh;
        Mail.ListChanged += ReadAgain;
        Reading.Changed += Refresh;
        Selection.Changed += Refresh;
        Categories.Changed += Refresh;
        listKey = KeyOfList;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            reference = DotNetObjectReference.Create(this);
            module ??= new(Script, "./Components/Mail/MessageList.razor.js");
            await module.RunAsync("watchKeys", host, reference);
            await module.RunAsync("watchSwipes", host, reference);
        }

        if (shownRow != Reading.RowId)
        {
            // Whoever goes through the list by keyboard sees where they are.
            shownRow = Reading.RowId;
            module ??= new(Script, "./Components/Mail/MessageList.razor.js");
            await module.RunAsync("reveal", host);
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private void ReadAgain() => _ = InvokeAsync(async () =>
    {
        // Another folder or another order starts at the top, with a list of its own.
        var key = KeyOfList;
        if (key != listKey || rows is null)
        {
            (listKey, newer, seenUntil) = (key, 0, null);
            StateHasChanged();
            return;
        }

        // One after the other. While the list is read it is empty for a moment, and a second reading would take that for its place.
        isOutdated = true;
        if (isReadingAgain)
        {
            return;
        }

        isReadingAgain = true;
        try
        {
            while (isOutdated && rows is { } list)
            {
                isOutdated = false;
                await ReadAgainAsync(list);
            }
        }
        finally
        {
            isReadingAgain = false;
        }
    });

    /// <summary>Mail that arrives above must not push away what somebody is reading.</summary>
    private async Task ReadAgainAsync(Virtualize<ListEntry> list)
    {
        module ??= new(Script, "./Components/Mail/MessageList.razor.js");
        var isScrolled = await module.GetAsync("remember", false, host);
        seenUntil = isScrolled ? seenUntil : null;
        await list.RefreshDataAsync();
        newer = isScrolled && seenUntil is { } last && Mail.View is { IsSearch: false, SortBy: "receivedAt", IsDescending: true }
            ? await Mail.CountSinceAsync(last.Time, last.Messages) : 0;
        StateHasChanged();
        await module.RunAsync("restore", host);
    }

    private async ValueTask<ItemsProviderResult<ListEntry>> ReadAsync(ItemsProviderRequest request)
    {
        var (entries, total) = await Mail.ReadAsync(request.StartIndex, Math.Max(1, request.Count), request.CancellationToken);
        seenUntil ??= request.StartIndex == 0 ? YoungestOf(entries.Select(entry => entry.Row).OfType<MessageRow>()) : null;
        return new(entries, total);
    }

    /// <summary>
    /// The time of the youngest message, and everything that is here from then on. Pinned messages stand above younger ones, and one with a
    /// date in the future, as some come with from another server, must not make all that arrives look old.
    /// </summary>
    private (DateTimeOffset Time, IReadOnlySet<Guid> Messages)? YoungestOf(IEnumerable<MessageRow> rows)
    {
        var (all, now) = (rows.Select(row => row.Message).ToList(), Clock.GetUtcNow());
        return all.Where(message => message.ReceivedAt <= now).Select(message => (DateTimeOffset?)message.ReceivedAt).Max() is { } youngest
            ? (youngest, all.Where(message => message.ReceivedAt >= youngest).Select(message => message.Id).ToHashSet()) : null;
    }

    private async Task ShowNewAsync()
    {
        ReachTop();
        await module!.RunAsync("showTop", host);
    }

    /// <summary>In which folder a hit lies, if that is not clear anyway.</summary>
    private string? PlaceOf(MessageRow row) =>
        Mail.View is { IsAllInboxes: true } and not { IsSearch: true, IsEverywhere: true } ? Accounts.Find(row.Message.AccountId)?.Address
        : Mail.IsAcrossFolders && Mail.Folders.FirstOrDefault(folder => folder.Id == row.Message.FolderId) is { } folder ? Text.FolderName(folder) : null;

    /// <summary>A message of a conversation is often in another folder, such as an own answer.</summary>
    private string? PlaceOf(MessageSummary message) =>
        message.FolderId == Mail.Folder?.Id || Mail.Folders.FirstOrDefault(folder => folder.Id == message.FolderId) is not { } folder ? null
        : folder.AccountId != Mail.Folder?.AccountId && Accounts.Find(folder.AccountId) is { } account ? $"{Text.FolderName(folder)} · {account.Address}" : Text.FolderName(folder);

    private void HandleGroupKey(KeyboardEventArgs args, string group, bool isOpen)
    {
        if (args.Key == (isOpen ? "ArrowLeft" : "ArrowRight"))
        {
            Mail.ToggleGroup(group);
        }
    }

    private async Task CloseConversationAsync(Guid rowId)
    {
        await Mail.ToggleConversationAsync(rowId);
        await FocusRowAsync(rowId);
    }

    private async Task SearchInAsync(bool isEverywhere, bool withSubfolders = false)
    {
        await Mail.ShowAsync(Mail.View with { IsEverywhere = isEverywhere, WithSubfolders = withSubfolders, IsInBody = false });
        Mail.ExtendSearch();
    }

    private void RepeatSearch()
    {
        Mail.StopSearch();
        _ = SearchInAsync(Mail.View.IsEverywhere, Mail.View.WithSubfolders);
    }

    /// <summary>A command of one menu can open the next. That one is not drawn by itself, because the event was one of the menu that has closed.</summary>
    private void ShowMenu(MouseEventArgs args, IReadOnlyList<MenuItem> items)
    {
        menu = new(args.ClientX, args.ClientY, items);
        StateHasChanged();
    }

    private void OpenMenu(MessageRow row, MouseEventArgs args)
    {
        var isMany = Selection.Contains(row.RowId) && Selection.Count > 1;
        var message = row.Message;
        var isUnread = row.Thread is { } thread ? thread.UnreadCount > 0 : message.IsUnread;
        var (isFlagged, isPinned) = (row.Thread?.IsFlagged ?? message.IsFlagged, row.Thread?.IsPinned ?? message.IsPinned);
        ShowMenu(args,
        [
            .. isMany ? Array.Empty<MenuItem>() :
            [
                new("mail.reply", Text["Reply"], () => Write.InvokeAsync(new("reply", message.Id)), "reply"),
                new("mail.replyAll", Text["ReplyAll"], () => Write.InvokeAsync(new("replyAll", message.Id)), "replyAll"),
                new("mail.forward", Text["Forward"], () => Write.InvokeAsync(new("forward", message.Id)), "forward")
            ],
            new("mail.forwardAttached", Text["ForwardAttached"], () => ForwardAttachedAsync(row), IsDisabled: isMany && (Selection.IsWholeList || Selection.Count > MostAttached)),
            .. Compose.Active is null || Selection.IsWholeList ? Array.Empty<MenuItem>() : [new("mail.attachToDraft", Text["AttachToDraft"], () => AttachToDraftAsync(row), "attachment")],
            .. isMany || message.Kind != "invitation" ? Array.Empty<MenuItem>() :
                Answers.Select((entry, index) => new MenuItem($"mail.invitation.{entry.Answer}", Text[$"Calendar.Answer.{entry.Answer}"], () => AnswerAsync(row, entry.Answer), entry.Icon, StartsGroup: index == 0)),
            new("mail.markRead", Text[isUnread ? "MarkRead" : "MarkUnread"], () => ActAsync(row, new("setRead", isUnread)), "mail", StartsGroup: true),
            new("mail.flag", Text[isFlagged ? "Unflag" : "Flag"], () => ActAsync(row, new("setFlagged", !isFlagged)), "flag"),
            new("mail.pin", Text[isPinned ? "Unpin" : "Pin"], () => ActAsync(row, new("setPinned", !isPinned)), "pin"),
            new("mail.categorize", $"{Text["Categorize"]}…", () => ChooseCategory(row, args), "tag"),
            .. Settings.QuickSteps.Count == 0 || (isMany && Selection.IsWholeList) ? Array.Empty<MenuItem>() : [new("mail.quickStep", $"{Text["QuickSteps"]}…", () => ChooseStep(row, args), "steps")],
            new("mail.archive", Text["Archive"], () => ActAsync(row, new("archive")), "archive", StartsGroup: true),
            new("mail.trash", Text["Delete"], () => ActAsync(row, new("delete")), "trash"),
            new("mail.move", $"{Text["MoveTo"]}…", () => ChooseFolderAsync(row, "move", "MoveTo", "Move"), "move"),
            new("mail.copy", $"{Text["CopyTo"]}…", () => ChooseFolderAsync(row, "copy", "CopyTo", "Copy"), IsDisabled: isMany && Selection.IsWholeList),
            Mail.Folder?.Role == "junk" ? new("mail.notJunk", Text["NotJunk"], () => ActAsync(row, new("markNotJunk")), "inbox") : new("mail.junk", Text["MarkJunk"], () => ActAsync(row, new("markJunk")), "junk"),
            .. isMany ? Array.Empty<MenuItem>() :
            [
                new("mail.message.always", $"{Text["AlwaysMove"]}…", () => LeaveAsync(row, FilingDialogs.AlwaysMoveAsync(Filing, Shell, Text, Mail.Folders, message)), "move", IsDisabled: message.From is null || !Accounts.HasRules(message.AccountId), StartsGroup: true),
                new("mail.message.ignore", $"{Text["Ignore"]}…", () => LeaveAsync(row, FilingDialogs.IgnoreAsync(Filing, Shell, Text, message)), "mute", IsDisabled: !Accounts.HasRules(message.AccountId)),
                new("mail.message.rule", Text["CreateRule"], () => CreateRule.InvokeAsync(message), "filter", IsDisabled: message.From is null || !Accounts.HasRules(message.AccountId))
            ]
        ]);
    }

    public async Task OpenWindowAsync(MessageRow row)
    {
        if (Mail.Folder?.Role != "drafts")
        {
            module ??= new(Script, "./Components/Mail/MessageList.razor.js");
            await module.RunAsync("openWindow", $"{Navigation.BaseUri}mail/message/{row.Message.Id}");
        }
    }

    /// <summary>Of a conversation the message that stands in the list.</summary>
    private Task ForwardAttachedAsync(MessageRow row) => Write.InvokeAsync(new("new", AttachedMessageIds: MessagesOf(row)));

    private async Task AttachToDraftAsync(MessageRow row)
    {
        if (Compose.Active is { } session)
        {
            await Compose.AttachMessagesAsync(session, MessagesOf(row));
        }
    }

    /// <summary>Of everything that is chosen, if the row is among it.</summary>
    internal IReadOnlyList<Guid> MessagesOf(MessageRow row) =>
        [.. (Selection.Contains(row.RowId) ? Selection.RowIds.Select(Mail.FindRow).OfType<MessageRow>() : [row]).Select(chosen => chosen.Message.Id).Take(MostAttached)];

    /// <summary>As the buttons of the card in the message. Where the card has more to say than the menu could, it opens instead.</summary>
    private async Task AnswerAsync(MessageRow row, string answer)
    {
        // Called from an entry of the menu, which renders only itself.
        var message = row.Message;
        Show(new(Text["Calendar.Invitation.answering"]));
        if (await Invitations.AnswerUnseenAsync(message.Id, answer) is not { } card)
        {
            Show(null);
            await (row.Thread is null ? Opened.InvokeAsync(row) : MessageOpened.InvokeAsync((row, message)));
            return;
        }

        var title = card.Title is { Length: > 0 } named ? named : Text["Calendar.NoTitle"];
        var said = new AnswerNotice($"{Text[$"Calendar.Invitation.my.{answer}"]}{(card.InformsOrganizer ? "" : $" {Text["Calendar.Invitation.notInformed"]}")}",
            card is { DisplayStart: { } start, DisplayEnd: { } end } ? $"{title}, {Text.When(CalendarItem.Parse(start), CalendarItem.Parse(end), card.IsAllDay)}" : title, card.InformsOrganizer ? null : message.Id);
        Show(said);
        if (card.InformsOrganizer && Settings.DeletesInvitations)
        {
            await ActOnMessage.InvokeAsync((message, new("delete")));
        }

        if (said.Unheard is null)
        {
            await Task.Delay(NoticeTime, Clock);
            if (notice == said)
            {
                Show(null);
            }
        }
    }

    private void Show(AnswerNotice? said)
    {
        notice = said;
        StateHasChanged();
    }

    private Task WriteToOrganizerAsync(Guid messageId)
    {
        notice = null;
        return Write.InvokeAsync(new("reply", messageId));
    }

    private Task ChooseCategory(MessageRow row, MouseEventArgs args)
    {
        ShowMenu(args, [.. Categories.Items.Select(category =>
        {
            var isOn = row.Message.Categories.Contains(category.Keyword);
            return new MenuItem("mail.categorize.one", Text.CategoryName(category), () => ActAsync(row, new("categorize", !isOn, Category: category.Keyword)), IsChecked: isOn, Colour: category.Color);
        })]);
        return Task.CompletedTask;
    }

    private Task ChooseStep(MessageRow row, MouseEventArgs args)
    {
        ShowMenu(args, [.. Settings.QuickSteps.Select(step => new MenuItem("mail.quickStep.run", step.Name,
            () => Run.InvokeAsync((Selection.Contains(row.RowId) || row.RowId == Reading.RowId ? null : row.RowId, step)), "steps", IsDisabled: QuickSteps.ToActions(step, Mail.Folders, Categories.Items) is null))]);
        return Task.CompletedTask;
    }

    private async Task ChooseFolderAsync(MessageRow row, string action, string title, string confirm)
    {
        if (await Shell.ChooseFolderAsync(new(Text[title], Text[confirm], [], FirstAccountId: row.Message.AccountId)) is { FolderId: { } folder })
        {
            await ActAsync(row, new(action, FolderId: folder));
        }
    }

    private async Task LeaveAsync(MessageRow row, Task<bool> work)
    {
        if (await work && row.RowId == Reading.RowId)
        {
            await OpenRowLeft.InvokeAsync();
        }
    }

    /// <summary>This row alone, whatever is ticked, like the other commands on it.</summary>
    private async Task MoveAsync(MessageRow row)
    {
        if (await Shell.ChooseFolderAsync(new(Text["MoveTo"], Text["Move"], [], FirstAccountId: row.Message.AccountId)) is { FolderId: { } folder })
        {
            await ActOn.InvokeAsync((row.RowId, new("move", FolderId: folder)));
        }
    }

    private Task ActAsync(MessageRow row, MessageAction action) =>
        Selection.Contains(row.RowId) || row.RowId == Reading.RowId ? Act.InvokeAsync(action) : ActOn.InvokeAsync((row.RowId, action));

    private Task FilterAsync(string value) => Mail.ShowAsync(Mail.View with { Filter = value });

    private async Task ToggleConversationsAsync(bool isOn)
    {
        await Settings.SetConversationsAsync(isOn);
        await Mail.SetConversationsAsync(Settings.Conversations);
    }

    private void Select(Guid rowId, bool isRange)
    {
        if (isRange)
        {
            Selection.ExtendTo(rowId);
        }
        else
        {
            Selection.Toggle(rowId);
        }
    }

    private void ToggleAll(ChangeEventArgs args)
    {
        if (args.Value is true)
        {
            Selection.SelectAll();
        }
        else
        {
            Selection.Clear();
        }
    }

    /// <param name="Detail">Which meeting it is about.</param>
    /// <param name="Unheard">The message whose organiser has heard nothing of the answer. This stays until somebody closes it.</param>
    private sealed record AnswerNotice(string Title, string? Detail = null, Guid? Unheard = null);

    private sealed record OpenMenuState(double Left, double Top, IReadOnlyList<MenuItem> Items);
}
