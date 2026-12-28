using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

/// <summary>
/// Finds the conversation of new messages. Ids of messages that have not been seen yet are remembered as well, so the order of
/// arrival does not matter. A message that connects two conversations merges them into the older one.
/// </summary>
internal sealed class ThreadAssigner(CowlookDbContext database, AccountScope scope)
{
    /// <returns>The conversation of each message, in the same order.</returns>
    public async Task<IReadOnlyList<Guid>> AssignAsync(IReadOnlyList<RemoteMessage> messages, CancellationToken cancellationToken)
    {
        if (messages.Count == 0)
        {
            return [];
        }

        var keys = messages.Select(ThreadKeys.Of).ToArray();
        var account = scope.AccountId.Value;
        var all = keys.SelectMany(list => list).Distinct().ToArray();
        var threads = await database.ThreadRefs
            .Where(row => row.AccountId == account && row.Account!.PrincipalId == scope.PrincipalId.Value && all.Contains(row.RefKey))
            .ToDictionaryAsync(row => row.RefKey, row => row.ThreadId, cancellationToken);
        var stored = threads.Keys.ToHashSet();
        var merged = new Dictionary<Guid, Guid>();
        var result = new Guid[messages.Count];
        for (var index = 0; index < keys.Length; index++)
        {
            var found = keys[index].Where(threads.ContainsKey).Select(key => Resolve(threads[key])).Distinct().Order().ToArray();
            var thread = found.Length == 0 ? ThreadId.New().Value : found[0];
            foreach (var other in found.Skip(1))
            {
                merged[other] = thread;
            }

            foreach (var key in keys[index])
            {
                threads.TryAdd(key, thread);
            }

            result[index] = thread;
        }

        database.ThreadRefs.AddRange(threads.Where(pair => !stored.Contains(pair.Key))
            .Select(pair => new ThreadRefEntity { AccountId = account, RefKey = pair.Key, ThreadId = Resolve(pair.Value) }));
        foreach (var group in merged.Keys.GroupBy(Resolve))
        {
            var (target, old) = (group.Key, group.ToArray());
            await database.Messages.Where(row => row.AccountId == account && row.Account!.PrincipalId == scope.PrincipalId.Value && old.Contains(row.ThreadId))
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.ThreadId, target), cancellationToken);
            await database.ThreadRefs.Where(row => row.AccountId == account && row.Account!.PrincipalId == scope.PrincipalId.Value && old.Contains(row.ThreadId))
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.ThreadId, target), cancellationToken);
        }

        return [.. result.Select(Resolve)];

        Guid Resolve(Guid thread)
        {
            while (merged.TryGetValue(thread, out var target))
            {
                thread = target;
            }

            return thread;
        }
    }
}
