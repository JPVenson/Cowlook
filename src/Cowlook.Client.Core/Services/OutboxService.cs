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
    private readonly HashSet<Guid> _expected = [];
    private IReadOnlyList<OutboxItem> _items = [];

    public OutboxService(IComposeRepository repository, ClientSession session, TimeProvider clock)
    {
        (_repository, _session, _clock) = (repository, session, clock);
        session.Ended += () => _items = [];
    }

    public event Action? Changed;

    public IReadOnlyList<OutboxItem> Open => [.. _items.Where(item => (item.State is not ("done" or "canceled") || (item.State == "done" && item.Warnings.Count > 0)) && IsLatest(item))];

    /// <summary>
    /// Whatever needs a person is told even in a new tab. A message that simply leaves is told only where it was sent.
    /// </summary>
    public IReadOnlyList<OutboxItem> Notices =>
    [
        .. _items.Where(item => !_dismissed.Contains(item.Id) && IsLatest(item) && item.State switch
        {
            "failed" or "unknown" => true,
            "scheduled" => IsWatched(item) && !item.IsHiddenCopy && item.NotBefore - _clock.GetUtcNow() < FarAway,
            "running" or "waiting" => IsWatched(item) && !item.IsHiddenCopy,
            "done" => (IsWatched(item) && !item.IsHiddenCopy) || item.Warnings.Count > 0,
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

    public void Expect(Guid draftId) => _expected.Add(draftId);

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
            return item.IsHiddenCopy ? null : item.DraftId;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            await LoadAsync();
            return null;
        }
    }

    public Task ResolveAsync(Guid id, string decision)
    {
        _watched.Add(id);
        return ChangeAsync(token => _repository.ResolveAsync(id, decision, token));
    }

    public Task RescheduleAsync(Guid id, DateTimeOffset? sendAt)
    {
        if (sendAt is null)
        {
            _watched.Add(id);
        }

        return ChangeAsync(token => _repository.RescheduleAsync(id, sendAt, token));
    }

    public Task<bool> StoreSentCopyAsync(Guid id) => ChangeAsync(token => _repository.StoreSentCopyAsync(id, token));

    public string GetMessageAddress(Guid id) => _repository.GetMessageAddress(id);

    public IReadOnlyList<string> FindRefused(OutboxItem item)
    {
        // The detail begins with the addresses, and then says what the server has answered.
        if (item is not { State: "failed", IsHiddenCopy: false, Problem: ProblemCodes.RecipientRefused, Detail: { } detail } || detail.IndexOf(": ", StringComparison.Ordinal) is not (> 0 and var end))
        {
            return [];
        }

        var named = detail[..end].Split(", ");
        string[] refused = [.. item.Recipients.Where(address => named.Contains(address, StringComparer.OrdinalIgnoreCase))];
        return refused.Length < item.Recipients.Count ? refused : [];
    }

    public async Task<bool> SendWithoutRefusedAsync(OutboxItem item, int undoSeconds)
    {
        try
        {
            var refused = FindRefused(item);
            var draft = await _repository.GetAsync(item.DraftId, _session.Lifetime);
            draft = await _repository.SaveAsync(draft.Id, draft.ToContent() with { To = Rest(draft.To), Cc = Rest(draft.Cc), Bcc = Rest(draft.Bcc) }, draft.Etag, _session.Lifetime);
            Track(await _repository.SendAsync(draft.Id, new(draft.Etag, undoSeconds), _session.Lifetime));
            return true;

            IReadOnlyList<MailAddress> Rest(IReadOnlyList<MailAddress> people) => [.. people.Where(person => !refused.Contains(person.Address, StringComparer.OrdinalIgnoreCase))];
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            await LoadAsync();
            return false;
        }
    }

    /// <summary>
    /// A failed attempt is history as soon as the same draft is sent again. The times decide only between two failures, because the clock of
    /// a server can step back, and then what was sent last looks older than what was taken back before it.
    /// </summary>
    private bool IsLatest(OutboxItem item) => item.State != "failed" || item.IsHiddenCopy || !_items.Any(other => other.DraftId == item.DraftId && other.Id != item.Id && !other.IsHiddenCopy
        && (other.State is not ("failed" or "canceled") || other.CreatedAt > item.CreatedAt));

    private bool IsWatched(OutboxItem item) => _watched.Contains(item.Id) || _expected.Contains(item.DraftId);

    private async Task<bool> ChangeAsync(Func<CancellationToken, Task<OutboxItem>> change)
    {
        try
        {
            Replace(await change(_session.Lifetime));
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            await LoadAsync();
            return false;
        }
    }

    private void Replace(OutboxItem item)
    {
        _items = [item, .. _items.Where(other => other.Id != item.Id)];
        Changed?.Invoke();
    }
}
