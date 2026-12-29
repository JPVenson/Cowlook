using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <remarks>The answer costs the server a look at every message, so nobody asks for each new one.</remarks>
public sealed class QuotaService : IQuotaService
{
    private static readonly TimeSpan Freshness = TimeSpan.FromMinutes(10);
    private readonly IMailService _mail;
    private readonly TimeProvider _clock;
    private readonly Dictionary<Guid, Entry> _known = [];

    public QuotaService(IMailService mail, ILiveService live, ClientSession session, TimeProvider clock)
    {
        (_mail, _clock) = (mail, clock);
        live.ChangeReceived += Follow;
        session.Ended += _known.Clear;
    }

    public event Action? Changed;

    public (long Used, long Limit)? Find(Guid accountId)
    {
        if (!_known.TryGetValue(accountId, out var entry))
        {
            _known[accountId] = entry = new() { IsOutdated = true };
        }

        if (entry.IsOutdated && !entry.IsAsking && (entry.AskedAt is not { } asked || _clock.GetUtcNow() - asked >= Freshness))
        {
            _ = AskAsync(accountId, entry);
        }

        return entry.Value;
    }

    private async Task AskAsync(Guid accountId, Entry entry)
    {
        (entry.IsAsking, entry.IsOutdated, entry.AskedAt) = (true, false, _clock.GetUtcNow());
        var storage = await _mail.GetStorageAsync(accountId);
        entry.IsAsking = false;

        // Without an answer the old numbers stay, and the next change asks again.
        var value = storage is { UsedBytes: { } used, LimitBytes: > 0 and var limit } ? (used, limit) : ((long, long)?)null;
        if (storage is not null && value != entry.Value)
        {
            entry.Value = value;
            Changed?.Invoke();
        }
    }

    private void Follow(ChangeEvent change)
    {
        if (change.Type is StateTypes.Message or StateTypes.Folder)
        {
            foreach (var (_, entry) in _known.Where(known => change.AccountId is null || known.Key == change.AccountId))
            {
                entry.IsOutdated = true;
            }
        }
    }

    private sealed class Entry
    {
        public (long Used, long Limit)? Value { get; set; }
        public DateTimeOffset? AskedAt { get; set; }
        public bool IsOutdated { get; set; }
        public bool IsAsking { get; set; }
    }
}
