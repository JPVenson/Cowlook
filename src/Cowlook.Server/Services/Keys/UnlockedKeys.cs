using System.Collections.Concurrent;
using System.Security.Cryptography;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Keys;

/// <summary>
/// Secret keys whose passphrase was entered. They are only in memory, belong to one session, and go with it or when nobody has used them
/// for a while. After a restart everybody enters the passphrase again.
/// </summary>
internal sealed class UnlockedKeys(TimeProvider clock)
{
    public static readonly TimeSpan IdleTime = TimeSpan.FromHours(1);
    private readonly ConcurrentDictionary<(SessionId Session, Guid Key), Entry> _entries = new();

    private sealed record Entry(PrincipalId Person, byte[] Secret, DateTimeOffset UsedAt);

    public void Add(PrincipalId person, SessionId session, Guid key, byte[] secret)
    {
        Sweep();
        _entries[(session, key)] = new(person, secret, clock.GetUtcNow());
    }

    public byte[]? Find(SessionId session, Guid key)
    {
        Sweep();
        if (!_entries.TryGetValue((session, key), out var entry))
        {
            return null;
        }

        _entries.TryUpdate((session, key), entry with { UsedAt = clock.GetUtcNow() }, entry);
        return entry.Secret;
    }

    public void Forget(SessionId session, Guid key) => Remove(entry => entry.Key == (session, key));

    /// <summary>The key was deleted.</summary>
    public void Forget(Guid key) => Remove(entry => entry.Key.Key == key);

    public void Forget(SessionId session) => Remove(entry => entry.Key.Session == session);

    public void Forget(PrincipalId person) => Remove(entry => entry.Value.Person == person);

    private void Sweep()
    {
        var oldest = clock.GetUtcNow() - IdleTime;
        Remove(entry => entry.Value.UsedAt < oldest);
    }

    private void Remove(Func<KeyValuePair<(SessionId Session, Guid Key), Entry>, bool> matches)
    {
        foreach (var entry in _entries.Where(matches).ToArray())
        {
            if (_entries.TryRemove(entry.Key, out var removed))
            {
                CryptographicOperations.ZeroMemory(removed.Secret);
            }
        }
    }
}
