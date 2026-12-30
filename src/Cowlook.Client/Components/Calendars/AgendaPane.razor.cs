using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Today and the six days after it, beside mail (specs/ui-05, section 13). What needs a form opens in the calendar.</summary>
public sealed partial class AgendaPane : IDisposable
{
    private const int DayCount = 7;

    private readonly SurfaceActions actions;
    private IReadOnlyList<DateOnly> days = [];
    private CalendarItem? peeked;
    private string? peekAnchor;
    private EventDialogs dialogs = default!;
    private ElementReference title;
    private ITimer? timer;

    public AgendaPane() => actions = new(
        EventCallback.Factory.Create<EventBlock>(this, Peek),
        EventCallback.Factory.Create<EventBlock>(this, block => Read(block.Item)),
        EventCallback.Factory.Create<(EventBlock Block, MouseEventArgs Args)>(this, entry => Peek(entry.Block)),
        EventCallback.Factory.Create<(EventBlock Block, KeyboardEventArgs Args)>(this, entry => HandleEventKeyAsync(entry.Block.Item, entry.Args)),
        EventCallback.Factory.Create<DateOnly>(this, day => Navigation.NavigateTo(CalendarAddress.Of(CalendarView.Day, day))),
        EventCallback.Factory.Create<(DateOnly Day, Guid? CalendarId)>(this, wanted => Navigation.NavigateTo(CalendarAddress.Of(CalendarView.Day, wanted.Day))));

    [Inject] private ICalendarService Calendar { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Somebody has just asked for the pane, so it gets the focus.</summary>
    [Parameter] public bool TakesFocus { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>As it is by now. The card closes if the event has gone.</summary>
    private CalendarItem? Peeked => peeked is null ? null : Calendar.Items.FirstOrDefault(item => item.Key == peeked.Key);

    public void Dispose()
    {
        timer?.Dispose();
        Calendar.Changed -= Refresh;
        Settings.Changed -= Refresh;
    }

    protected override async Task OnInitializedAsync()
    {
        Calendar.Changed += Refresh;
        Settings.Changed += Refresh;

        // The pane stays open over midnight.
        timer = Clock.CreateTimer(_ => _ = InvokeAsync(ShowAsync), null, TimeSpan.FromSeconds(61 - Calendar.Now.Second), TimeSpan.FromMinutes(1));
        _ = Calendar.OpenAsync();
        await ShowAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && TakesFocus)
        {
            await title.FocusAsync();
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private async Task ShowAsync()
    {
        if (days.Count == 0 || days[0] != Calendar.Today)
        {
            days = [.. Enumerable.Range(0, DayCount).Select(Calendar.Today.AddDays)];
            await Calendar.ShowAsync(days[0], days[^1].AddDays(1));
            StateHasChanged();
        }
    }

    private async Task ReloadAsync()
    {
        await Calendar.OpenAsync();
        await Calendar.ReloadAsync();
    }

    private void Create()
    {
        var start = Calendar.Now.Date.AddHours(Calendar.Now.Hour + 1);
        var (from, to) = Settings.Calendar.TimesFrom(start);
        Navigation.NavigateTo(CalendarAddress.ForNewEvent(from, to));
    }

    private void ShowMore() => Navigation.NavigateTo(CalendarAddress.Of(CalendarView.Agenda, Calendar.Today.AddDays(DayCount)));

    private void Peek(EventBlock block) => (peeked, peekAnchor) = (block.Item, $"[data-cl-anchor='{block.AnchorKey}']");

    private void ClosePeek() => (peeked, peekAnchor) = (null, null);

    private void Read(CalendarItem item) => Navigation.NavigateTo(CalendarAddress.Of(item.Event.EventId, item.Event.OccurrenceKey, "view"));

    private async Task EditAsync(CalendarItem item, string? scope)
    {
        ClosePeek();
        scope ??= item.Event is { IsRecurring: true, OccurrenceKey: not null } ? await dialogs.AskScopeAsync(item.Event) : "all";
        if (scope is not null)
        {
            Navigation.NavigateTo(CalendarAddress.Of(item.Event.EventId, item.Event.OccurrenceKey, scope));
        }
    }

    private Task<bool> DeleteAsync(CalendarItem item, string? scope)
    {
        ClosePeek();
        return dialogs.DeleteAsync(item.Event, scope);
    }

    private Task ChangeTimeAsync(CalendarItem item)
    {
        ClosePeek();
        return dialogs.ChangeTimeAsync(item);
    }

    private Task AnswerAsync(CalendarItem item, string response)
    {
        ClosePeek();
        return dialogs.RespondAsync(item.Event, response);
    }

    private Task HandleEventKeyAsync(CalendarItem item, KeyboardEventArgs args) =>
        args is { Key: "Delete", CtrlKey: false, MetaKey: false, AltKey: false } && (item.Event.CanEdit || item.Event.HasAttendees) ? DeleteAsync(item, null) : Task.CompletedTask;

    /// <summary>The keys of the mail page stay outside: Delete means the event here and not the open message.</summary>
    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" && peeked is null ? Closed.InvokeAsync() : Task.CompletedTask;
}
