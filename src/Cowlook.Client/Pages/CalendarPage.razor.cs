using Cowlook.Client.Components.Calendars;
using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Pages;

/// <summary>
/// The calendar. The address says what is shown, so the buttons of the browser work; panels beside an event are not part of it,
/// the form for an event is (specs/ui-05).
/// </summary>
public sealed partial class CalendarPage : IDisposable
{
    /// <summary>With fewer columns than this it is a phone, which starts with the agenda.</summary>
    private const int NarrowCapacity = 5;
    private static readonly string[] Answers = ["accepted", "tentative", "declined"];

    private readonly SurfaceActions actions;
    private CalendarView view = CalendarView.Week;
    private DateOnly anchor;
    private int dayCount = 1;
    private int capacity;
    private int agendaDays = CalendarDays.AgendaDays;
    private IReadOnlyList<DateOnly> days = [];
    private CalendarAddress address = new();
    private double? wantedHour;
    private int slotMinutes;
    private bool isRefreshing;
    private bool showsPane = true, showsJump, hasScrolled, wasSplit, keepsPanels, isLeaving;
    private SlotRange? selection;
    private EventEdit? quick, continued;
    private EventResult? failure;
    private EventMove? moving;
    private bool isMovedByKeys;
    private (DateOnly Day, Guid? CalendarId)? moreOf;
    private string? peekKey, peekAnchor, focusKey;
    private MouseEventArgs menuAt = new();
    private CalendarItem? menuOf;
    private OpenForm? form;
    private EventDetail? reading;
    private string? panel;
    private CalendarSummary? renamed;
    private CalendarSourceSummary? changedSource;
    private ITimer? timer;
    private CalendarSurface? surface;
    private EventDialogs dialogs = default!;
    private EventForm? formView;
    private QuickEventForm? quickView;
    private ElementReference main, drawerButton, drawerClose;
    private SearchField? searchBox;
    private Func<ValueTask>? focusAfterRender;

    public CalendarPage() => actions = new(
        EventCallback.Factory.Create<EventBlock>(this, block => Peek(block.Item.Key, $"[data-cl-anchor='{block.AnchorKey}']")),
        EventCallback.Factory.Create<EventBlock>(this, OpenAsync),
        EventCallback.Factory.Create<(EventBlock Block, MouseEventArgs Args)>(this, entry => ShowMenu(entry.Block, entry.Args)),
        EventCallback.Factory.Create<(EventBlock Block, KeyboardEventArgs Args)>(this, entry => HandleEventKeyAsync(entry.Block.Item, entry.Args)),
        EventCallback.Factory.Create<DateOnly>(this, OpenDay),
        EventCallback.Factory.Create<(DateOnly Day, Guid? CalendarId)>(this, wanted => moreOf = wanted));

    [Inject] private ICalendarService Calendar { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private IEventSearchService Search { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    /// <summary>Only makes every address below the calendar lead here. What it says is read from the address itself.</summary>
    [Parameter] public string? Rest { get; set; }

    /// <summary>A colleague who shares a calendar, as the link in a message says.</summary>
    [SupplyParameterFromQuery(Name = "share")] private string? WantedShare { get; set; }

    /// <summary>Whose calendars the dialog looks for, and the same before the own calendars are known.</summary>
    private string? colleague, awaitedColleague;

    /// <summary>The dialog is there for files that were dropped, perhaps on a calendar.</summary>
    private bool hasDropped;

    /// <summary>The event that gets another title.</summary>
    private CalendarItem? titled;
    private Guid? droppedInto;

    private DayOfWeek FirstDay => Settings.Calendar.FirstDay(Text.Culture);
    private string Title => days.Count == 0 ? "" : Text.RangeTitle(view, anchor, days);
    private bool IsSearching => Search.Text.Trim().Length > 0;
    private CalendarItem? Peeked => peekKey is null ? null : (IsSearching ? Search.Upcoming.Concat(Search.Past) : Calendar.Items).FirstOrDefault(item => item.Key == peekKey);
    private string? SelectedKey => peekKey ?? menuOf?.Key ?? moving?.Item.Key;

    /// <summary>
    /// What the server knows, with the event at its new place that somebody is moving right now. As soon as the change is on its way
    /// the service shows it there by itself.
    /// </summary>
    private IReadOnlyList<CalendarItem> Shown => moving is null || Calendar.Items.Any(item => item.IsPending && item.Key == moving.Item.Key) ? Visible
        : [.. Visible.Where(item => item.Key != moving.Item.Key), moving.Moved];

    /// <summary>The calendars that can stand side by side, in the order of the list.</summary>
    private IReadOnlyList<CalendarSummary> Side => [.. Calendar.Calendars.Where(calendar => calendar is { IsVisible: true, HoldsEvents: true })];

    /// <summary>A phone has no room for that.</summary>
    private bool CanSplit => view is not (CalendarView.Month or CalendarView.Agenda) && capacity >= NarrowCapacity && Side.Count > 1;
    private bool IsSplit => CanSplit && Settings.Calendar.IsSplit;

    private IReadOnlyList<CalendarItem> Visible => Calendar.Filter is { IsOn: true } filter ? [.. Calendar.Items.Where(item => filter.Matches(item.Event))] : Calendar.Items;

    public void Dispose()
    {
        timer?.Dispose();
        Calendar.Changed -= Refresh;
        Search.Changed -= Refresh;
        Settings.Changed -= FollowSettings;
        _ = Search.SearchAsync("");
        Navigation.LocationChanged -= FollowLocation;
        Shell.Leave(this);
        Shell.Report(null);
        Shell.Cover(this, false);
    }

    protected override async Task OnInitializedAsync()
    {
        Calendar.Changed += Refresh;
        Search.Changed += Refresh;
        Settings.Changed += FollowSettings;
        Navigation.LocationChanged += FollowLocation;
        Shell.Enter(this, ShortcutAsync, SynchroniseAsync);
        anchor = Calendar.Today;
        (view, dayCount) = (Settings.Calendar.View, Settings.Calendar.DayCount);
        timer = Clock.CreateTimer(_ => Refresh(), null, TimeSpan.FromSeconds(60 - Calendar.Now.Second), TimeSpan.FromMinutes(1));

        // The events are asked for at the same time. They appear as soon as both answers are there.
        _ = Calendar.OpenAsync();
        awaitedColleague = WantedShare;
        await FollowAddressAsync();
        OfferColleague();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            // Without a focus in the frame its keys reach nobody.
            await main.FocusAsync(preventScroll: true);
        }

        if (wasSplit != IsSplit || slotMinutes != Settings.Calendar.SlotMinutes)
        {
            // These are other hours, which begin at midnight, or higher ones, so that something else would be in sight.
            (wasSplit, slotMinutes, hasScrolled) = (IsSplit, Settings.Calendar.SlotMinutes, false);
        }

        if (!hasScrolled && capacity > 0 && surface is not null && view is not (CalendarView.Month or CalendarView.Agenda))
        {
            hasScrolled = true;
            await surface.ScrollToAsync(wantedHour ?? StartOfDay());
            wantedHour = null;
        }

        if (focusKey is { } key && surface is not null)
        {
            focusKey = null;
            await surface.FocusAsync(key);
        }

        if (focusAfterRender is { } focus)
        {
            focusAfterRender = null;
            await focus();
        }
    }

    /// <summary>One change is often told several times in a row. Drawing the calendar once is enough.</summary>
    private void Refresh() => _ = InvokeAsync(async () =>
    {
        if (isRefreshing)
        {
            return;
        }

        isRefreshing = true;
        OfferColleague();
        await Task.Yield();
        isRefreshing = false;
        StateHasChanged();
    });

    /// <remarks>
    /// Parameters of a route arrive later than the address changes, and the frame can render in between. So the address is what counts.
    /// </remarks>
    private void FollowLocation(object? sender, LocationChangedEventArgs args) => _ = InvokeAsync(async () =>
    {
        await FollowAddressAsync();
        StateHasChanged();
    });

    private void FollowSettings() => _ = InvokeAsync(ShowAsync);

    /// <summary>An hour before work begins, or the present if that lies outside of it.</summary>
    private double StartOfDay()
    {
        var work = days.Where(day => Settings.Calendar.WorkDays.Contains(day.DayOfWeek)).Select(day => Settings.Calendar.HoursOn(day.DayOfWeek).Start)
            .DefaultIfEmpty(Settings.Calendar.WorkStart).Min().ToTimeSpan().TotalHours;
        var now = Calendar.Now.TimeOfDay.TotalHours;
        return Math.Max(0, days.Contains(Calendar.Today) && (now < work - 1 || now > work + 7) ? now - 2 : work - 1);
    }

    private async Task FollowAddressAsync()
    {
        if (CalendarAddress.Parse(Navigation.ToBaseRelativePath(Navigation.Uri)) is not { } wanted)
        {
            return;
        }

        address = wanted;
        if (!keepsPanels)
        {
            ClosePanels();
        }

        keepsPanels = false;
        if (address.IsNew || address is { EventId: not null, Edit: not null })
        {
            await OpenFormAsync();
            return;
        }

        (form, reading, continued) = (null, null, null);
        if (address.EventId is { } id)
        {
            await FindAsync(id);
            return;
        }

        if (address.View is { } shown)
        {
            (view, anchor) = (shown, address.Date);
            dayCount = shown == CalendarView.Day ? address.DayCount : dayCount;
        }
        else
        {
            anchor = Calendar.Today;
        }

        await ShowAsync();
    }

    private async Task ShowAsync()
    {
        days = view == CalendarView.Agenda
            ? [.. Enumerable.Range(0, agendaDays).Select(anchor.AddDays)]
            : CalendarDays.Of(view, anchor, FirstDay, Settings.Calendar.WorkDays, dayCount, capacity == 0 ? 7 : capacity);
        var reading = Calendar.ShowAsync(days[0], days[^1].AddDays(1));
        Refresh();
        await reading;
        Shell.Report(Text.Say("Announcement", Title, Visible.Count));
    }

    private async Task FitAsync(int columns)
    {
        var isFirst = capacity == 0;
        if (columns == capacity)
        {
            return;
        }

        capacity = columns;
        if (isFirst && columns < NarrowCapacity && address is { View: null, EventId: null, IsNew: false })
        {
            view = CalendarView.Agenda;
        }

        await ShowAsync();
    }

    /// <param name="replaces">The person has not chosen these days, they follow from something else. Then a search goes on.</param>
    private void Go(CalendarView shown, DateOnly day, bool replaces = false)
    {
        if (!replaces)
        {
            _ = Search.SearchAsync("");
        }

        if (shown != view || day != anchor)
        {
            agendaDays = CalendarDays.AgendaDays;
        }

        Navigation.NavigateTo(CalendarAddress.Of(shown, day, dayCount), replace: replaces);
    }

    private async Task ShowViewAsync(CalendarView wanted)
    {
        hasScrolled &= wanted is not (CalendarView.Month or CalendarView.Agenda);
        Go(wanted, anchor);
        if (capacity >= NarrowCapacity)
        {
            // A phone has its own habits and leaves those of the desk alone.
            var name = wanted.ToString();
            await Settings.SetCalendarAsync(null, new(char.ToLowerInvariant(name[0]) + name[1..], dayCount));
        }
    }

    private Task ShowDaysAsync(int count)
    {
        dayCount = count;
        return ShowViewAsync(CalendarView.Day);
    }

    private Task SearchAsync(string text)
    {
        ClosePanels();
        return Search.SearchAsync(text);
    }

    private async Task EndSearchAsync()
    {
        ClosePanels();
        hasScrolled = false;
        await Search.SearchAsync("");
        focusAfterRender = () => main.FocusAsync(preventScroll: true);
    }

    private Task NoteWebNoticeAsync() => Settings.SetCalendarAsync(null, new(WebCalendarNoticeSeen: true));

    private void Step(int direction) => Go(view, CalendarDays.Step(view, anchor, direction, days.Count));

    private void Jump(DateOnly day)
    {
        ClosePanels();
        if (panel is not null)
        {
            OpenDrawer(false);
        }

        if (day == Calendar.Today)
        {
            hasScrolled = false;
        }

        Go(view, day);
    }

    private void OpenDay(DateOnly day)
    {
        ClosePanels();
        dayCount = 1;
        Go(CalendarView.Day, day);
    }

    private async Task ShowMoreAsync()
    {
        if (view == CalendarView.Agenda && agendaDays < 366)
        {
            agendaDays += CalendarDays.AgendaDays;
            await ShowAsync();
        }
    }

    private async Task SynchroniseAsync()
    {
        Shell.Report(Text["Calendar.Loading"]);
        if (!await Calendar.SynchroniseAsync())
        {
            dialogs.Tell(new(Text["Calendar.NotConnected"], Text["Retry"], SynchroniseAsync));
        }
    }

    private async Task ChangeSettingsAsync(CalendarSettingsPatch patch)
    {
        await Settings.SetCalendarAsync(patch);
    }

    private void ClosePanels()
    {
        (peekKey, peekAnchor, menuOf, moreOf, quick, selection, showsJump) = (null, null, null, null, null, null, false);
        (moving, isMovedByKeys) = (null, false);
    }

    // Events

    private void Peek(string key, string at)
    {
        if (moving is null)
        {
            ClosePanels();
            (peekKey, peekAnchor) = (key, at);
        }
    }

    private void ClosePeek() => (peekKey, peekAnchor) = (null, null);

    private void ShowMenu(EventBlock block, MouseEventArgs args)
    {
        ClosePanels();
        (menuOf, menuAt) = (block.Item, args);
    }

    private void CloseMenu() => (menuOf, focusKey) = (null, menuOf?.Key);

    private List<MenuItem> MenuItemsOf(CalendarItem item)
    {
        var summary = item.Event;
        var items = new List<MenuItem> { new("calendar.event.open", Text["Calendar.Open"], () => ReadAsync(item), "calendar") };
        if (summary.CanRespond)
        {
            items.AddRange(Answers.Select((answer, index) => new MenuItem($"calendar.event.{answer}", Text[$"Calendar.Answer.{answer}"], () => AnswerAsync(summary, answer), StartsGroup: index == 0)));
            items.AddRange(EventDialogs.CanDelegate(summary, Calendar, Accounts) ? [new MenuItem("calendar.event.delegated", $"{Text["Calendar.Answer.delegated"]}…", () => AnswerAsync(summary, EventDialogs.Delegated))] : []);
        }

        if (summary.CanEdit)
        {
            var (isFree, isPrivate) = (summary.ShowAs == "free", summary.Classification != "normal");
            items.Add(new("calendar.event.edit", Text["Calendar.Edit"], () => EditAsync(item, null), "compose", StartsGroup: true));
            items.Add(new("calendar.event.rename", $"{Text["Calendar.Rename"]}…", () => AskTitle(item)));
            items.Add(new("calendar.event.showAs", Text[isFree ? "Calendar.ShowBusy" : "Calendar.ShowFree"], () => ChangeAsync(item, new(ShowAs: isFree ? "busy" : "free"))));
            items.Add(new("calendar.event.private", Text["Calendar.Private"], () => ChangeAsync(item, new(Classification: isPrivate ? "normal" : "private")), "lock", IsChecked: isPrivate));
            items.Add(new("calendar.event.changeTime", Text["Calendar.ChangeTime"], () => ChangeTimeAsync(item), "clock"));
            items.Add(new("calendar.event.moveMode", Text["Calendar.MoveWithKeys"], () => BeginMoveAsync(item), "move"));
        }

        if (Calendar.DefaultCalendar is not null)
        {
            items.Add(new("calendar.event.duplicate", Text["Calendar.Duplicate"], () => DuplicateAsync(item), "copy", StartsGroup: !summary.CanEdit));
        }

        items.Add(new("calendar.event.forward", Text["Forward"], () => ForwardAsync(item), "forward"));
        if (summary.CanEdit || (summary.HasAttendees && Calendar.FindCalendar(summary.CalendarId)?.CanWrite == true))
        {
            items.Add(new("calendar.event.delete", Text[summary is { HasAttendees: true, IsOrganizer: true } ? "Calendar.CancelMeeting" : summary.CanEdit ? "Calendar.Delete" : "Calendar.Remove"], () => DeleteAsync(item, null), "trash", StartsGroup: true));
        }

        return items;
    }

    private Task OpenAsync(EventBlock block)
    {
        if (moving is not null)
        {
            return CommitMoveAsync();
        }

        ClosePanels();
        return block.Item.Event.CanEdit ? EditAsync(block.Item, null) : ReadAsync(block.Item);
    }

    private Task ReadAsync(CalendarItem item)
    {
        ClosePanels();
        Navigation.NavigateTo(CalendarAddress.Of(item.Event.EventId, item.Event.OccurrenceKey, "view"));
        return Task.CompletedTask;
    }

    private async Task EditAsync(CalendarItem item, string? scope)
    {
        ClosePanels();
        scope ??= item.Event is { IsRecurring: true, OccurrenceKey: not null } ? await dialogs.AskScopeAsync(item.Event) : "all";
        if (scope is not null)
        {
            Navigation.NavigateTo(CalendarAddress.Of(item.Event.EventId, item.Event.OccurrenceKey, scope));
        }
        else
        {
            focusKey = item.Key;
        }
    }

    private async Task DeleteAsync(CalendarItem item, string? scope)
    {
        ClosePanels();
        if (!await dialogs.DeleteAsync(item.Event, scope))
        {
            focusKey = item.Key;
        }
    }

    private async Task AnswerAsync(EventSummary summary, string response)
    {
        ClosePanels();
        await dialogs.RespondAsync(summary, response);
        if (reading is not null)
        {
            LeaveForm(anchor);
        }
    }

    private async Task ForwardAsync(CalendarItem item)
    {
        ClosePanels();
        Navigation.NavigateTo("mail");
        await Compose.ParkAsync();
        await Compose.OpenAsync(Text.Forwarded(item));
    }

    /// <summary>The form for messages is part of the mail page.</summary>
    private async Task ProposeAsync(CalendarItem item)
    {
        ClosePanels();
        if (await dialogs.AskProposalAsync(item) is not { } wanted)
        {
            focusKey = item.Key;
            return;
        }

        var seed = Text.Proposal(item.Event.Title, (item.Start, item.End), (wanted.Start, wanted.End), item.Event.IsAllDay, Session.DisplayName, Calendar.Zone,
            new(item.Event.Start, item.Event.End, Calendar.Zone, item.Event.EventId, item.Event.OccurrenceKey));
        Navigation.NavigateTo("mail");
        await Compose.ParkAsync();
        await Compose.OpenAsync(seed);
    }

    private async Task ChangeTimeAsync(CalendarItem item)
    {
        ClosePanels();
        await dialogs.ChangeTimeAsync(item);
        focusKey = item.Key;
    }

    /// <summary>After a drag. The event stays where it was dropped while questions are asked, and goes back if the answer is no.</summary>
    private async Task MoveAsync(EventMove move)
    {
        ClosePanels();
        if (move.IsCopy)
        {
            await DropCopyAsync(move);
            return;
        }

        moving = move;
        await (move.CalendarId is { } target ? dialogs.MoveToAsync(move, target) : dialogs.MoveAsync(move));
        (moving, focusKey) = (null, move.Item.Key);
    }

    /// <summary>Prints what is on the screen, with the same filter.</summary>
    private async Task PrintAsync()
    {
        ClosePanels();
        var hasSeveral = Calendar.Calendars.Count(calendar => calendar.IsVisible) > 1;
        var html = CalendarPrint.Create(Text, days, Visible, view == CalendarView.Month ? anchor.Month : null, item => hasSeveral ? Calendar.FindCalendar(item.Event.CalendarId)?.Name : null);
        await using var printer = new ScriptModule(Script, "./Components/Mail/MessageCard.razor.js");
        await printer.RunAsync("print", html, Title, Array.Empty<string[]>());
    }

    private void SetFilter(EventFilter filter)
    {
        ClosePanels();
        Calendar.Filter = filter;
    }

    private async Task ChangeAsync(CalendarItem item, EventPatch patch)
    {
        ClosePanels();
        await dialogs.ChangeAsync(item, patch);
        focusKey = item.Key;
    }

    private Task AskTitle(CalendarItem item)
    {
        ClosePanels();
        (titled, panel) = (item, "Title");
        Shell.Cover(this, true);
        StateHasChanged();
        return Task.CompletedTask;
    }

    private async Task TitleAsync(string title)
    {
        ClosePanel();
        if (titled is { } item && title != item.Event.Title)
        {
            await ChangeAsync(item, new(Title: title));
        }
    }

    /// <summary>Opens the form with a new event that is like this one. Nothing exists until it is saved.</summary>
    private async Task DuplicateAsync(CalendarItem item)
    {
        ClosePanels();
        continued = await CopyAsync(item);
        await ContinueInFormAsync();
    }

    /// <summary>A copy that was dropped is there at once. With other people it waits in the form, because saving it invites them.</summary>
    private async Task DropCopyAsync(EventMove move)
    {
        if (await CopyAsync(move.Item, move.CalendarId) is not { } copy)
        {
            return;
        }

        copy.Shift(move.Start - move.Item.Start);
        if (copy.HasAttendees)
        {
            continued = copy;
            await ContinueInFormAsync();
            return;
        }

        await StoreNewAsync(copy);
    }

    private async Task<EventEdit?> CopyAsync(CalendarItem item, Guid? calendarId = null)
    {
        var target = Calendar.FindCalendar(calendarId ?? item.Event.CalendarId) is { CanWrite: true } wanted ? wanted : Calendar.DefaultCalendar;
        var detail = target is null ? null : await Calendar.GetAsync(item.Event.EventId, item.Event.OccurrenceKey);
        if (detail is null)
        {
            dialogs.Tell(new(Text[target is null ? "Calendar.NothingWritable" : "Calendar.Problem.gone"]));
            return null;
        }

        return EventEdit.Duplicate(detail, target!.Id, detail.Summary.IsOrganizer && target.CanInvite, Calendar.Zone, Settings.Calendar.DefaultReminder);
    }

    private async Task BeginMoveAsync(CalendarItem item)
    {
        ClosePanels();
        (moving, isMovedByKeys, focusKey) = (new(item, item.Start, item.End), true, item.Key);
        Shell.Report(Text["Calendar.MoveHelp"]);
        await (surface?.HoldArrowsAsync(true) ?? Task.CompletedTask);
    }

    private async Task CommitMoveAsync()
    {
        var move = moving!;
        await EndMoveAsync();
        if (!move.IsNone)
        {
            await MoveAsync(move);
        }
    }

    private async Task EndMoveAsync()
    {
        (focusKey, moving, isMovedByKeys) = (moving?.Item.Key, null, false);
        await (surface?.HoldArrowsAsync(false) ?? Task.CompletedTask);
    }

    /// <summary>The keys that act on the event with the focus, or on the one that is being moved.</summary>
    private Task HandleEventKeyAsync(CalendarItem item, KeyboardEventArgs args)
    {
        if (moving is { } move && isMovedByKeys)
        {
            return MoveByKeyAsync(move, args);
        }

        if (args.CtrlKey || args.MetaKey || args.AltKey)
        {
            return Task.CompletedTask;
        }

        return args.Key switch
        {
            "Delete" when item.Event.CanEdit || item.Event.HasAttendees => DeleteAsync(item, null),
            "F2" when item.Event.CanEdit && !item.IsPending => AskTitle(item),
            "m" or "M" when item.Event.CanEdit && !item.IsPending && view != CalendarView.Agenda => BeginMoveAsync(item),
            _ => Task.CompletedTask
        };
    }

    private Task MoveByKeyAsync(EventMove move, KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            Shell.Report(Text["Calendar.MoveCancelled"]);
            return EndMoveAsync();
        }

        var isByDays = move.Item.IsBar || view == CalendarView.Month;
        var step = Settings.Calendar.StepMinutes;
        TimeSpan? by = args.Key switch
        {
            "ArrowLeft" => TimeSpan.FromDays(-1),
            "ArrowRight" => TimeSpan.FromDays(1),
            "ArrowUp" => isByDays ? TimeSpan.FromDays(-7) : TimeSpan.FromMinutes(-step),
            "ArrowDown" => isByDays ? TimeSpan.FromDays(7) : TimeSpan.FromMinutes(step),
            _ => null
        };
        if (by is not { } distance)
        {
            return Task.CompletedTask;
        }

        // With Shift only the end moves: by a step of the hours, or by a day where there are no hours.
        var isResize = args.ShiftKey && (isByDays ? args.Key is "ArrowLeft" or "ArrowRight" : args.Key is "ArrowUp" or "ArrowDown");
        var changed = isResize ? move with { End = move.End + distance } : move with { Start = move.Start + distance, End = move.End + distance };
        if (changed.End - changed.Start >= (move.Item.Event.IsAllDay ? TimeSpan.FromDays(1) : TimeSpan.FromMinutes(Math.Min(step, Math.Max(1, (move.Item.End - move.Item.Start).TotalMinutes)))))
        {
            (moving, focusKey) = (changed, move.Item.Key);
            Shell.Report(Text.When(changed.Start, changed.End, move.Item.Event.IsAllDay));
            if (!days.Contains(DateOnly.FromDateTime(changed.Start)))
            {
                return FollowMoveAsync(DateOnly.FromDateTime(changed.Start));
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>An event that is moved out of sight takes the calendar along.</summary>
    private Task FollowMoveAsync(DateOnly day)
    {
        anchor = day;
        return ShowAsync();
    }

    // New events

    private async Task SelectAsync((SlotRange Range, bool IsDouble) chosen)
    {
        var (range, isDouble) = chosen;
        if (isMovedByKeys)
        {
            await EndMoveAsync();
        }

        if (!range.IsAllDay && range.End - range.Start == TimeSpan.FromMinutes(Settings.Calendar.StepMinutes))
        {
            // A click says when it begins and not how long it is.
            range = range with { End = range.Start + Settings.Calendar.DefaultDuration };
        }

        if (!range.IsAllDay)
        {
            var (from, to) = Settings.Calendar.LeaveBreak(range.Start, range.End);
            range = range with { Start = from, End = to };
        }

        if (NewEdit(range.Start, range.End, range.IsAllDay, range.CalendarId) is not { } edit)
        {
            dialogs.Tell(new(Text["Calendar.NothingWritable"]));
            return;
        }

        ClosePanels();
        if (isDouble)
        {
            continued = edit;
            await ContinueInFormAsync();
            return;
        }

        (quick, selection) = (edit, range with { CalendarId = edit.CalendarId });
    }

    /// <param name="calendarId">The one somebody has clicked into. If it is read-only, the event goes where new ones usually go.</param>
    private EventEdit? NewEdit(DateTime start, DateTime end, bool isAllDay, Guid? calendarId = null) => (calendarId is { } id && Calendar.FindCalendar(id) is { CanWrite: true } wanted ? wanted : Calendar.DefaultCalendar) is { } target
        ? EventEdit.Create(target.Id, start, end, isAllDay, Calendar.Zone, Settings.Calendar.DefaultReminder) : null;

    private void BeginNew()
    {
        // The next half hour if today is on the screen, otherwise the beginning of work on that day.
        var now = Calendar.Now;
        var start = days.Contains(Calendar.Today) ? now.Date.AddMinutes((Math.Floor(now.TimeOfDay.TotalMinutes / 30) + 1) * 30)
            : (view == CalendarView.Month ? anchor : days[0]) is var first ? first.ToDateTime(Settings.Calendar.HoursOn(first.DayOfWeek).Start) : default;
        ClosePanels();
        (start, var end) = Settings.Calendar.TimesFrom(start);
        continued = NewEdit(start, end, isAllDay: false);
        _ = ContinueInFormAsync();
    }

    private void CloseQuick()
    {
        (quick, selection) = (null, null);
        focusAfterRender = () => main.FocusAsync(preventScroll: true);
    }

    private void FollowQuick() => selection = quick is null ? null : new(quick.StartDate.ToDateTime(quick.IsAllDay ? TimeOnly.MinValue : quick.StartTime),
        quick.IsAllDay ? quick.EndDate.AddDays(1).ToDateTime(TimeOnly.MinValue) : quick.EndDate.ToDateTime(quick.EndTime), quick.IsAllDay, quick.CalendarId);

    private async Task AbandonQuickAsync()
    {
        if (await AskToDiscardAsync())
        {
            CloseQuick();
        }
    }

    private async Task SaveQuickAsync()
    {
        var edit = quick!;
        CloseQuick();
        await StoreNewAsync(edit);
    }

    private async Task StoreNewAsync(EventEdit edit)
    {
        var result = await Calendar.CreateAsync(edit.EventId, edit.CalendarId, edit.ToDraft());
        if (!result.IsDone)
        {
            // Nothing that was typed gets lost: the form takes it and says what went wrong.
            (continued, failure) = (edit, result);
            await ContinueInFormAsync();
        }
        else
        {
            focusKey = CalendarItem.KeyOf(edit.EventId, null);
        }
    }

    private Task ContinueInFormAsync()
    {
        continued ??= quick;
        ClosePanels();
        if (continued is not null)
        {
            var (start, end) = (continued.StartDate.ToDateTime(continued.StartTime), continued.EndDate.ToDateTime(continued.EndTime));
            Navigation.NavigateTo(CalendarAddress.ForNewEvent(start, end));
        }

        return Task.CompletedTask;
    }

    // The form

    private async Task<bool> AskToDiscardAsync()
    {
        if (await dialogs.ConfirmAsync(Text["Calendar.Discard.title"], null, Text["Calendar.Discard"], Text["Calendar.KeepEditing"]))
        {
            return true;
        }

        FocusForm();
        return false;
    }

    /// <summary>A question takes the focus. Whoever goes on writing gets it back.</summary>
    private void FocusForm()
    {
        focusAfterRender = () => formView?.FocusAsync() ?? quickView?.FocusAsync() ?? ValueTask.CompletedTask;
        StateHasChanged();
    }

    private async Task OpenFormAsync()
    {
        await Calendar.OpenAsync();
        if (days.Count == 0)
        {
            _ = ShowAsync();
        }

        if (address.EventId is not { } id)
        {
            var start = address.Start ?? Calendar.Now.Date.AddHours(Calendar.Now.Hour + 1);
            var (from, to) = address.End is { } end && end > start ? (start, end) : Settings.Calendar.TimesFrom(start);
            var edit = continued ?? NewEdit(from, to, isAllDay: false);
            if (edit is not null && Calendar.Seed is { } seed)
            {
                (edit.Title, edit.Description, edit.Required) = (seed.Title, seed.Description, Calendar.FindCalendar(edit.CalendarId)?.CanInvite == true ? seed.People : []);
            }

            (form, reading, continued, Calendar.Seed) = (edit is null ? null : new(edit, Failure: failure), null, null, null);
            failure = null;
            return;
        }

        var isSeries = address.Edit == "all";
        var detail = await Calendar.GetAsync(id, isSeries ? null : address.OccurrenceKey);
        if (detail is null)
        {
            LeaveForm(anchor);
            dialogs.Tell(new(Text["Calendar.Problem.gone"]));
            return;
        }

        if (!isSeries && CalendarItem.From(detail.Summary).FirstDay is var first && !days.Contains(first))
        {
            // The calendar behind the form shows the day of the event.
            anchor = first;
            _ = ShowAsync();
        }

        (form, reading) = address.Edit is not ("all" or "this" or "following") || !detail.Summary.CanEdit
            ? (null, detail)
            : (new OpenForm(EventEdit.Open(detail, address.Edit, Calendar.Zone, Settings.Calendar.DefaultReminder), detail), (EventDetail?)null);
        StateHasChanged();
    }

    private async Task<EventResult> SaveFormAsync(bool overwrites)
    {
        var edit = form!.Edit;
        if (edit.StopsRepeating && !await dialogs.ConfirmAsync(Text["Calendar.StopRepeating.title"], Text["Calendar.StopRepeating.text"], Text["Calendar.Save"]))
        {
            FocusForm();
            return new(Code: ProblemCodes.ExceptionsAffected);
        }

        var result = edit.IsNew
            ? await Calendar.CreateAsync(edit.EventId, edit.CalendarId, edit.ToDraft())
            : edit.ChangesEvent ? await dialogs.ApplyAsync((exceptions, replaces) => Calendar.SaveAsync(edit, exceptions, replaces), edit.CanShift, tells: false, overwrites) : new();
        if (result.IsDone && edit.ChangesCalendar)
        {
            // Everything else is stored by now. If this fails a notice says so, and the form has nothing left to keep.
            await dialogs.ApplyAsync((_, _) => Calendar.MoveToAsync(edit.Original!, edit.CalendarId));
        }

        if (result.IsDone)
        {
            var day = result.Event is { } stored ? CalendarItem.From(stored.Summary).FirstDay : anchor;
            isLeaving = true;
            LeaveForm(days.Contains(day) || edit.Scope == "all" && !edit.IsNew ? anchor : day);
            Shell.Report(Text["Calendar.Saved"]);
        }
        else if (result.Code == ProblemCodes.ExceptionsAffected)
        {
            FocusForm();
        }

        return result;
    }

    private async Task CloseFormAsync()
    {
        if (form?.Edit.HasChanges == true && !await AskToDiscardAsync())
        {
            return;
        }

        isLeaving = true;
        LeaveForm(anchor);
    }

    private async Task DeleteFromFormAsync()
    {
        if (form is not { Detail.Summary: { } summary, Edit: var edit })
        {
            return;
        }

        if (await dialogs.DeleteAsync(summary, edit.Scope))
        {
            isLeaving = true;
            LeaveForm(anchor);
        }
        else
        {
            FocusForm();
        }
    }

    private void EditSeries()
    {
        if (form?.Edit is { } edit)
        {
            Navigation.NavigateTo(CalendarAddress.Of(edit.EventId, edit.OccurrenceKey, "all"), replace: true);
        }
    }

    private async Task ReloadFormAsync()
    {
        form = null;
        await OpenFormAsync();
    }

    private void LeaveForm(DateOnly day)
    {
        (form, reading) = (null, null);
        Go(view, day, replaces: true);
    }

    /// <summary>The browser goes somewhere else while the form holds changes.</summary>
    private async Task HoldAsync(LocationChangingContext context)
    {
        if (isLeaving || form?.Edit.HasChanges != true)
        {
            isLeaving = false;
            return;
        }

        context.PreventNavigation();
        if (await AskToDiscardAsync())
        {
            isLeaving = true;
            form = null;
            Navigation.NavigateTo(context.TargetLocation);
        }
    }

    /// <summary>Shows the day of an event with the event opened: from a reminder, a mail or a link.</summary>
    private async Task FindAsync(Guid id)
    {
        await Calendar.OpenAsync();
        if (await Calendar.GetAsync(id, address.OccurrenceKey) is not { } detail)
        {
            dialogs.Tell(new(Text["Calendar.Problem.gone"]));
            Go(view, Calendar.Today, replaces: true);
            return;
        }

        var item = CalendarItem.From(detail.Summary);
        anchor = item.FirstDay;
        await ShowAsync();
        var key = item.Key;
        if (Calendar.Items.All(other => other.Key != key))
        {
            // A series without a key stands for its first occurrence.
            key = Calendar.Items.FirstOrDefault(other => other.Event.EventId == id)?.Key ?? key;
        }

        (hasScrolled, wantedHour) = (false, Math.Max(0, item.Start.TimeOfDay.TotalHours - 2));
        (peekKey, peekAnchor, keepsPanels) = (key, $"[data-cl-event='{key}']", true);
        Go(view, anchor, replaces: true);
    }

    // Calendars

    private void OpenDrawer(bool isOpen)
    {
        panel = isOpen ? "Calendars" : null;
        Shell.Cover(this, isOpen);
        focusAfterRender = isOpen ? () => drawerClose.FocusAsync() : () => drawerButton.FocusAsync();
    }

    private void AddCalendar() => OpenCalendarDialog(null);

    private void OfferColleague()
    {
        if (awaitedColleague is { } owner && Calendar.HasCalendars && panel is null)
        {
            (colleague, awaitedColleague) = (owner, null);
            OpenCalendarDialog(null);
        }
    }

    private void ShareCalendar(CalendarSummary calendar)
    {
        (renamed, panel) = (calendar, "Share");
        Shell.Cover(this, true);
    }

    private void PublishCalendar(CalendarSummary calendar)
    {
        (renamed, panel) = (calendar, "Publish");
        Shell.Cover(this, true);
    }

    private void ChangeSource(CalendarSourceSummary source) => OpenCalendarDialog(source);

    private void ImportDropped(Guid? into)
    {
        ClosePeek();
        (hasDropped, droppedInto) = (true, into);
        OpenCalendarDialog(null);
    }

    private void OpenCalendarDialog(CalendarSourceSummary? source)
    {
        (changedSource, panel) = (source, "Add");
        Shell.Cover(this, true);
    }

    private void Rename(CalendarSummary calendar)
    {
        (renamed, panel) = (calendar, "Name");
        Shell.Cover(this, true);
    }

    private void ClosePanel()
    {
        (panel, colleague, hasDropped, droppedInto) = (null, null, false, null);
        Shell.Cover(this, false);
    }

    private async Task NameCalendarAsync(string name)
    {
        ClosePanel();
        if (renamed is { } calendar)
        {
            await Calendar.ChangeCalendarAsync(calendar.Id, new(Name: name));
        }
    }

    private async Task DeleteCalendarAsync(CalendarSummary calendar)
    {
        ClosePanel();
        if (calendar.CanLeave
            ? await dialogs.ConfirmAsync(Text["Share.leave"], Text.Format("Share.leave.question", calendar.Name, calendar.Owner), Text["Share.leave"])
            : await dialogs.ConfirmAsync(Text["Calendar.DeleteCalendar.title"], Text.Say("DeleteCalendar.text", calendar.Name), Text["Calendar.DeleteCalendar"]))
        {
            await Calendar.DeleteCalendarAsync(calendar.Id);
        }
    }

    private async Task RemoveSourceAsync(CalendarSourceSummary source)
    {
        ClosePanel();
        var name = source.Kind == "server" ? source.Host : source.Name;
        if (await dialogs.ConfirmAsync(Text.Say("Source.remove.title", name), Text["Calendar.Source.remove.text"], Text["Calendar.Source.remove"]))
        {
            await Calendar.RemoveSourceAsync(source.Id);
        }
    }

    private async Task ShortcutAsync(KeyboardEventArgs args)
    {
        if (form is not null || reading is not null || args.CtrlKey || args.MetaKey)
        {
            return;
        }

        if (moving is not null && isMovedByKeys)
        {
            // The arrows arrive here as well when an event was moved into another column.
            return;
        }

        switch (args)
        {
            case { ShiftKey: true, AltKey: true, Code: "Digit1" or "Digit2" or "Digit3" or "Digit4" or "Digit5" }:
                await ShowViewAsync((CalendarView)(args.Code[^1] - '1'));
                StateHasChanged();
                break;
            case { ShiftKey: true, AltKey: true, Code: "KeyY" }:
                Jump(Calendar.Today);
                break;
            case { ShiftKey: true, AltKey: false, Key: "ArrowLeft" or "ArrowRight" }:
                Step(args.Key == "ArrowLeft" ? -1 : 1);
                break;
            case { AltKey: false, Key: "n" }:
                BeginNew();
                break;
            case { AltKey: false, Key: "/" }:
                await searchBox!.FocusAsync();
                break;
        }
    }
}
