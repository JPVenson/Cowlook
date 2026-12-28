using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <remarks>
/// A timer looks at the clock at least once a minute instead of waiting for hours: a computer that slept, or a tab the browser
/// has put to rest, would miss the right moment otherwise.
/// </remarks>
public sealed class ReminderService : IReminderService, IDisposable
{
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(500);

    /// <summary>Asked again this long before the list ends.</summary>
    private static readonly TimeSpan Reserve = TimeSpan.FromHours(1);

    private readonly IReminderRepository _repository;
    private readonly ClientSession _session;
    private readonly TimeProvider _clock;
    private readonly ITimer _timer;
    private readonly HashSet<string> _told = new(StringComparer.Ordinal);
    private IReadOnlyList<DueReminder> _items = [];
    private DateTimeOffset _until;
    private DateTimeOffset _lastLook;
    private bool _hasStarted;
    private bool _isSettling;
    private int _asked;

    public ReminderService(IReminderRepository repository, ILiveService live, ClientSession session, TimeProvider clock)
    {
        (_repository, _session, _clock) = (repository, session, clock);
        _timer = clock.CreateTimer(_ => Look(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        live.ChangeReceived += Follow;
        session.Ended += Clear;
    }

    public event Action? Changed;
    public event Action? Arrived;

    public IReadOnlyList<DueReminder> Due { get; private set; } = [];
    public bool HasError { get; private set; }

    public async Task LoadAsync()
    {
        _hasStarted = true;
        var number = ++_asked;
        try
        {
            var answer = await _repository.ListAsync(_clock.LocalTimeZone.Id, _session.Lifetime);
            if (number == _asked)
            {
                (_items, _until, HasError) = (answer.Items, answer.Until, false);
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasError = true;
            _session.EndIfRefused(exception);
        }

        _lastLook = _clock.GetUtcNow();
        Show();
        Wait();
    }

    public Task SnoozeAsync(IReadOnlyList<string> ids, int minutes)
    {
        var due = _clock.GetUtcNow().AddMinutes(minutes);
        return ChangeAsync([.. _items.Select(item => ids.Contains(item.Id) ? item with { DueAt = due, State = "snoozed" } : item)], ids,
            () => _repository.SnoozeAsync(new(ids, minutes), _session.Lifetime));
    }

    public Task DismissAsync(IReadOnlyList<string> ids) => ChangeAsync([.. _items.Where(item => !ids.Contains(item.Id))], ids,
        () => _repository.DismissAsync(new(ids), _session.Lifetime));

    public void Dispose() => _timer.Dispose();

    private async Task ChangeAsync(IReadOnlyList<DueReminder> guess, IReadOnlyList<string> ids, Func<Task> send)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var before = _items;

        // An older question must not bring back what was just put away.
        _asked++;
        _items = guess;
        _told.ExceptWith(ids);
        Show();
        try
        {
            await send();
            HasError = false;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            (_items, HasError) = (before, true);
            _session.EndIfRefused(exception);
            Show();
        }

        Wait();
    }

    private void Follow(ChangeEvent change)
    {
        if (_hasStarted && change.Type is (StateTypes.Reminder or StateTypes.Event or StateTypes.Task or StateTypes.Calendar))
        {
            _ = SettleAsync();
        }
    }

    private async Task SettleAsync()
    {
        if (_isSettling)
        {
            return;
        }

        _isSettling = true;
        await Task.Delay(SettleTime, _clock, _session.Lifetime).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        _isSettling = false;
        if (!_session.Lifetime.IsCancellationRequested)
        {
            await LoadAsync();
        }
    }

    private void Look()
    {
        var now = _clock.GetUtcNow();
        var hasSlept = now - _lastLook > 3 * LongestWait;
        _lastLook = now;
        if (hasSlept || now > _until - Reserve)
        {
            _ = LoadAsync();
            return;
        }

        Show();
        Wait();
    }

    private void Show()
    {
        var now = _clock.GetUtcNow();
        Due = [.. _items.Where(item => item.DueAt <= now).OrderBy(item => item.DueAt)];
        string[] news = [.. Due.Select(item => item.Id).Where(_told.Add)];
        Changed?.Invoke();
        if (news.Length > 0)
        {
            Arrived?.Invoke();
        }
    }

    private void Wait()
    {
        if (_session.Lifetime.IsCancellationRequested)
        {
            return;
        }

        var now = _clock.GetUtcNow();
        var next = _items.Where(item => item.DueAt > now).Select(item => item.DueAt - now).DefaultIfEmpty(LongestWait).Min();
        _timer.Change(TimeSpan.FromMilliseconds(Math.Clamp(next.TotalMilliseconds + 50, 50, LongestWait.TotalMilliseconds)), Timeout.InfiniteTimeSpan);
    }

    private void Clear()
    {
        _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        (_items, Due, _hasStarted) = ([], [], false);
        _told.Clear();
    }
}
