using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

public sealed class EventSearchService : IEventSearchService
{
    /// <summary>Long enough that a word is not looked for letter by letter.</summary>
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(250);

    private readonly ICalendarRepository _repository;
    private readonly ClientSession _session;
    private readonly TimeProvider _clock;
    private int _turn;

    public EventSearchService(ICalendarRepository repository, ILiveService live, ClientSession session, TimeProvider clock)
    {
        (_repository, _session, _clock) = (repository, session, clock);
        live.ChangeReceived += Follow;
        session.Ended += () => _ = SearchAsync("");
    }

    public event Action? Changed;

    public string Text { get; private set; } = "";
    public IReadOnlyList<CalendarItem> Upcoming { get; private set; } = [];
    public IReadOnlyList<CalendarItem> Past { get; private set; } = [];
    public bool IsSearching { get; private set; }
    public bool HasError { get; private set; }
    public bool IsTruncated { get; private set; }

    public async Task SearchAsync(string text)
    {
        var turn = ++_turn;
        Text = text;
        if (string.IsNullOrWhiteSpace(text))
        {
            Show([], 0, isTruncated: false);
            return;
        }

        IsSearching = true;
        Changed?.Invoke();
        await Task.Delay(TypingPause, _clock);
        if (turn != _turn)
        {
            return;
        }

        try
        {
            var found = await _repository.SearchEventsAsync(new(text, _clock.LocalTimeZone.Id), _session.Lifetime);
            if (turn == _turn)
            {
                Show([.. found.Items.Select(item => CalendarItem.From(item))], found.UpcomingCount, found.IsTruncated);
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            if (turn == _turn)
            {
                (IsSearching, HasError) = (false, true);
                Changed?.Invoke();
            }
        }
    }

    private void Show(CalendarItem[] items, int upcoming, bool isTruncated)
    {
        (Upcoming, Past, IsTruncated, IsSearching, HasError) = (items[..upcoming], items[upcoming..], isTruncated, false, false);
        Changed?.Invoke();
    }

    /// <summary>An event that was changed or deleted since then must not stay in the list as it was.</summary>
    private void Follow(ChangeEvent change)
    {
        if (Text.Length > 0 && change.Type is StateTypes.Event or StateTypes.Calendar)
        {
            _ = SearchAsync(Text);
        }
    }
}
