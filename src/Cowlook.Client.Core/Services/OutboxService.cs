using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class OutboxService : IOutboxService
{
    private static readonly TimeSpan FarAway = TimeSpan.FromMinutes(2);

    private readonly IComposeRepository _repository;
    private readonly ClientSession _session;
    private readonly TimeProvider _clock;
    private readonly HashSet<Guid> _dismissed = [];
    private readonly HashSet<Guid> _watched = [];
    private IReadOnlyList<OutboxItem> _items = [];

    public OutboxService(IComposeRepository repository, ClientSession session, TimeProvider clock)
    {
        (_repository, _session, _clock) = (repository, session, clock);
        session.Ended += () => _items = [];
    }

    public event Action? Changed;

    public IReadOnlyList<OutboxItem> Open => [.. _items.Where(item => item.State is not ("done" or "canceled") && IsLatest(item))];

    /// <summary>
    /// Whatever needs a person is told even in a new tab. A message that simply leaves is told only where it was sent.
    /// </summary>
    public IReadOnlyList<OutboxItem> Notices =>
    [
        .. _items.Where(item => !_dismissed.Contains(item.Id) && IsLatest(item) && item.State switch
        {
            "failed" or "unknown" => true,
            "scheduled" => _watched.Contains(item.Id) && item.NotBefore - _clock.GetUtcNow() < FarAway,
            "running" or "waiting" => _watched.Contains(item.Id),
            "done" => _watched.Contains(item.Id) || item.Warnings.Count > 0,
            _ => false
        })
    ];

    public async Task LoadAsync()
    {
        try
        {
            _items = await _repository.ListOutboxAsync(_session.Lifetime);
            Changed?.Invoke();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // The next change or the next start asks again.
            _session.EndIfRefused(exception);
        }
    }

    public void Track(OutboxItem item)
    {
        _watched.Add(item.Id);
        Replace(item);
    }

    public void Dismiss(Guid id)
    {
        _dismissed.Add(id);
        Changed?.Invoke();
    }

    public async Task<Guid?> CancelAsync(Guid id)
    {
        try
        {
            var item = await _repository.CancelAsync(id, _session.Lifetime);
            Replace(item);
            return item.DraftId;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            await LoadAsync();
            return null;
        }
    }

    public async Task ResolveAsync(Guid id, string decision)
    {
        try
        {
            _watched.Add(id);
            Replace(await _repository.ResolveAsync(id, decision, _session.Lifetime));
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            await LoadAsync();
        }
    }

    /// <summary>A failed attempt is history as soon as the same draft is sent again.</summary>
    private bool IsLatest(OutboxItem item) => !_items.Any(other => other.DraftId == item.DraftId && other.CreatedAt > item.CreatedAt);

    private void Replace(OutboxItem item)
    {
        _items = [item, .. _items.Where(other => other.Id != item.Id)];
        Changed?.Invoke();
    }
}
