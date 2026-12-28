using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

/// <summary>
/// Looks for words in whole messages. cowlook does not store what it does not show, so the mail server does the work; Dovecot
/// has an index for it.
/// </summary>
internal sealed class BodySearch(IMailboxEngine engine, IMessageRepository messages, TimeProvider clock)
{
    private const int MaxHits = 1000;

    /// <summary>Everything else on the connection waits for a search, so it must not take forever.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(8);

    /// <returns>What was found, or null if a folder could not be searched.</returns>
    public async Task<IReadOnlyCollection<MessageId>?> FindAsync(
        PrincipalScope scope, IReadOnlyList<FolderDto> folders, string text, CancellationToken cancellationToken)
    {
        var found = new HashSet<MessageId>();
        var isComplete = true;
        foreach (var group in folders.Where(folder => folder.IsSelectable && folder.Cursor is not null).GroupBy(folder => folder.AccountId))
        {
            var account = new AccountScope(scope.PrincipalId, group.Key);
            var hits = new List<(FolderId Folder, IReadOnlyList<long> Uids)>();
            try
            {
                isComplete &= await engine.RunAsync(account, JobPriority.Interactive, async (store, _) =>
                {
                    var start = clock.GetTimestamp();
                    foreach (var folder in group)
                    {
                        if (cancellationToken.IsCancellationRequested || clock.GetElapsedTime(start) > Limit)
                        {
                            return false;
                        }

                        try
                        {
                            hits.Add((folder.Id, await store.SearchAsync(folder.Path, text, MaxHits, cancellationToken)));
                        }
                        catch (Exception exception) when (exception is FolderChangedException or BackEndRefusedException)
                        {
                            // Somebody has just moved it. The other folders can still be searched.
                        }
                    }

                    return true;
                }, cancellationToken);
            }
            catch (Exception exception) when (exception is BackEndUnavailableException or CredentialRefusedException)
            {
                isComplete = false;
            }

            foreach (var (folder, uids) in hits.Where(hit => hit.Uids.Count != 0))
            {
                found.UnionWith((await messages.FindByUidAsync(account, folder, uids, cancellationToken)).Values);
            }
        }

        return isComplete ? found : null;
    }
}
