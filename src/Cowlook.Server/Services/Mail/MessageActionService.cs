using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

internal sealed class MessageActionService(
    IMessageRepository messages, IMessageListService lists, IFolderRepository folders, IDraftRepository drafts, ISnoozeRepository snoozes, IUnitOfWork unitOfWork,
    IMailboxEngine engine, MessageTransfer transfer, TimeProvider clock) : IMessageActionService
{
    private const int ChunkSize = 200;

    /// <summary>A copy cannot be asked for again, because nobody could tell what is done. So it has to fit into one request.</summary>
    private const int MostCopied = 100;
    private static readonly TimeSpan LongestSnooze = TimeSpan.FromDays(366);

    /// <summary>A long list is done in several requests, so that the person sees how far it is and nothing in between gives up (D-108).</summary>
    private static readonly TimeSpan LongestRun = TimeSpan.FromSeconds(15);

    public async Task<MessageBatchResponse> ApplyAsync(PrincipalScope scope, MessageBatchRequest request, CancellationToken cancellationToken)
    {
        var action = request.Action;
        if (request.Target.List is { } list)
        {
            return await ApplyAsync(scope, action, list, cancellationToken);
        }

        var isRelocation = action.Type is "move" or "archive" or "delete" or "markJunk" or "markNotJunk" or "snooze";
        var source = request.Target.SourceFolderId is { } sourceId ? new FolderId(sourceId) : (FolderId?)null;
        var ids = request.Target.MessageIds?.Select(id => new MessageId(id)).ToArray()
            ?? [.. (await messages.ListThreadMembersAsync(scope, [.. (request.Target.ThreadIds ?? []).Select(id => new ThreadId(id))], cancellationToken))
                .Where(member => source is null || member.FolderId == source).Select(member => member.Id)];
        var targets = await messages.ListTargetsAsync(scope, ids, cancellationToken);
        var results = new List<MessageResult>();
        var into = await FindTargetAsync(scope, action, cancellationToken);
        var (started, left) = (clock.GetTimestamp(), 0);

        // A message that has left the folder in the meantime counts as done (D-121).
        foreach (var group in targets.Where(target => !isRelocation || target.FolderId == source).GroupBy(target => (target.Account, target.FolderId, target.Path, target.UidValidity)))
        {
            if (into is not null && into.AccountId != group.Key.Account.AccountId)
            {
                var done = await TransferAsync(scope, action, into, [.. group], started, cancellationToken);
                results.AddRange(ToResults([.. done], null));
                left += group.Count() - done.Count;
                continue;
            }

            foreach (var chunk in group.Chunk(ChunkSize))
            {
                results.AddRange(await ApplyAsync(scope, action, chunk, cancellationToken));
            }
        }

        return new(ids.Length - left, results, left);
    }

    /// <summary>The folder of a move or a copy, which can be one of another mailbox. Null for every other action.</summary>
    private async Task<FolderDto?> FindTargetAsync(PrincipalScope scope, MessageAction action, CancellationToken cancellationToken) =>
        action is not { Type: "move" or "copy", FolderId: { } id } ? null
            : await folders.FindAsync(scope, new(id), cancellationToken) is { IsSelectable: true } folder ? folder : throw new ResourceNotFoundException("folder");

    /// <returns>What was done in the time one request may take.</returns>
    private async Task<IReadOnlyList<MessageTargetDto>> TransferAsync(
        PrincipalScope scope, MessageAction action, FolderDto into, MessageTargetDto[] chunk, long started, CancellationToken cancellationToken)
    {
        var isMove = action.Type == "move";
        if (!isMove && chunk.Length > MostCopied)
        {
            throw new RequestRefusedException(ProblemCodes.LimitExceeded, $"At most {MostCopied} messages can be copied into another mailbox at once.");
        }

        var source = await folders.FindAsync(scope, chunk[0].FolderId, cancellationToken) ?? throw new ResourceNotFoundException("folder");
        return await transfer.RunAsync(scope, source, into, chunk, isMove, () => !isMove || clock.GetElapsedTime(started) < LongestRun, cancellationToken);
    }

    private async Task<MessageBatchResponse> ApplyAsync(PrincipalScope scope, MessageAction action, MessageListTarget list, CancellationToken cancellationToken)
    {
        if (action.Type is "copy" or "snooze")
        {
            // A second request could not tell which of them are done.
            throw new RequestRefusedException(ProblemCodes.BadRequest, "This is not possible for a whole list.");
        }

        var ids = await lists.ResolveAsync(scope, list, cancellationToken);
        var targets = (await messages.ListTargetsAsync(scope, ids, cancellationToken)).Where(target => IsNeeded(action, target)).ToList();
        var (started, done) = (clock.GetTimestamp(), ids.Count - targets.Count);
        var into = await FindTargetAsync(scope, action, cancellationToken);
        foreach (var chunk in targets.GroupBy(target => (target.Account, target.FolderId, target.Path, target.UidValidity)).SelectMany(group => group.Chunk(ChunkSize)))
        {
            if (done > ids.Count - targets.Count && clock.GetElapsedTime(started) > LongestRun)
            {
                break;
            }

            if (into is not null && into.AccountId != chunk[0].Account.AccountId)
            {
                done += (await TransferAsync(scope, action, into, chunk, started, cancellationToken)).Count;
                continue;
            }

            await ApplyAsync(scope, action, chunk, cancellationToken);
            done += chunk.Length;
        }

        return new(done, [], ids.Count - done);
    }

    /// <summary>What already is as it should be costs the mail server nothing, and a repeated request gets on.</summary>
    private static bool IsNeeded(MessageAction action, MessageTargetDto target)
    {
        var value = action.Value ?? true;
        return action.Type switch
        {
            "setRead" => target.IsSeen != value, "setFlagged" => target.IsFlagged != value, "setPinned" => target.IsPinned != value,
            "categorize" when action.Category is { } category => target.Keywords.Contains(category, StringComparer.OrdinalIgnoreCase) != value,
            "move" => target.FolderId.Value != action.FolderId,
            _ => true
        };
    }

    private async Task<IReadOnlyList<MessageResult>> ApplyAsync(
        PrincipalScope scope, MessageAction action, MessageTargetDto[] chunk, CancellationToken cancellationToken)
    {
        var (account, folderId) = (chunk[0].Account, chunk[0].FolderId);
        var location = new RemoteLocation(chunk[0].Path, chunk[0].UidValidity, [.. chunk.Select(target => target.Uid)]);
        MarkChange? marks = action.Type switch
        {
            "setRead" => new(IsSeen: action.Value ?? true),
            "setFlagged" => new(IsFlagged: action.Value ?? true),
            "setPinned" => new(IsPinned: action.Value ?? true),
            "categorize" when action.Category is { } category => action.Value ?? true ? new(Added: [category]) : new(Removed: [category]),
            "categorize" => throw new RequestRefusedException(ProblemCodes.BadRequest),
            _ => null
        };
        if (marks is not null)
        {
            await engine.RunAsync(account, JobPriority.Command, async (store, services) =>
            {
                await store.ChangeMarksAsync(location, marks, CancellationToken.None);
                await StoreAsync(services, account, [folderId],
                    change => services.GetRequiredService<IMessageRepository>().ChangeMarksAsync(account, folderId, location.Uids, marks, change, CancellationToken.None), CancellationToken.None);
                return true;
            }, cancellationToken);
            return ToResults(chunk, folderId);
        }

        var known = await folders.ListAsync(scope, [account.AccountId], cancellationToken);
        var source = known.Single(folder => folder.Id == folderId);
        if (action.Type == "delete" && (action.IsPermanent || source.Role is FolderRoles.Trash or FolderRoles.Junk))
        {
            await engine.RunAsync(account, JobPriority.Command, async (store, services) =>
            {
                await store.DeleteAsync(location, CancellationToken.None);
                await StoreAsync(services, account, [folderId],
                    change => services.GetRequiredService<IMessageRepository>().RemoveAsync(account, folderId, location.Uids, change, CancellationToken.None), CancellationToken.None);
                return true;
            }, cancellationToken);
            return ToResults(chunk, null);
        }

        var target = action.Type is "move" or "copy"
            ? known.FirstOrDefault(folder => folder.Id.Value == action.FolderId && folder.IsSelectable) ?? throw new ResourceNotFoundException("folder")
            : await RequireRoleAsync(account, known, action.Type switch
            {
                "archive" => FolderRoles.Archive, "delete" => FolderRoles.Trash, "markJunk" => FolderRoles.Junk, "snooze" => FolderRoles.Snoozed, _ => FolderRoles.Inbox
            }, cancellationToken);
        if (target.Id == folderId)
        {
            return ToResults(chunk, folderId);
        }

        if (target.Cursor is null && action.Type != "copy")
        {
            // Somebody has just made it, and nobody has looked into it yet.
            target = (await LearnAsync(account, target.Path, cancellationToken)).FirstOrDefault(folder => folder.Id == target.Id) ?? target;
        }

        if (action.Type == "snooze")
        {
            // Noted before the message moves. A note without a message does no harm, a message without a note would never come back.
            await NoteSnoozeAsync(scope, account, chunk, location.Path, action.Until, cancellationToken);
        }

        var isConfirmed = await engine.RunAsync(account, JobPriority.Command, async (store, services) =>
        {
            if (action.Type == "copy")
            {
                await store.CopyAsync(location, target.Path, CancellationToken.None);
                engine.RequestSync(account);
                return true;
            }

            var moved = await store.MoveAsync(location, target.Path, CancellationToken.None);
            await StoreAsync(services, account, [folderId, target.Id], async change =>
            {
                var repository = services.GetRequiredService<IMessageRepository>();

                // New numbers fit only the numbering the store knows. Otherwise the next reading brings the messages with new ids.
                if (target.Cursor?.UidValidity == moved.UidValidity)
                {
                    await repository.RelocateAsync(account, folderId, target.Id, moved.NewUids, change, CancellationToken.None);
                }

                await repository.RemoveAsync(account, folderId, location.Uids, change, CancellationToken.None);
            }, CancellationToken.None);
            engine.RequestSync(account);
            return target.Cursor?.UidValidity == moved.UidValidity;
        }, cancellationToken);
        if (source.Role == FolderRoles.Drafts && action.Type == "delete")
        {
            // Whoever throws the message away does not want to go on writing it.
            await drafts.DeleteByCopyAsync(account, location.Path, location.Uids, cancellationToken);
        }

        return ToResults(chunk, isConfirmed ? target.Id : null);
    }

    private async Task NoteSnoozeAsync(PrincipalScope scope, AccountScope account, MessageTargetDto[] chunk, string path, DateTimeOffset? until, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (until is not { } time || time <= now || time > now + LongestSnooze)
        {
            throw new RequestRefusedException(ProblemCodes.BadRequest, "A message can be put off for a year at most.");
        }

        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        foreach (var target in chunk)
        {
            if (await messages.FindDetailAsync(scope, target.Id, cancellationToken) is not { InternetMessageId: { } id })
            {
                throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount, "A message without an id of its own cannot be found again.");
            }

            await snoozes.PutAsync(new(Guid.CreateVersion7(), account, id, path, time.ToUniversalTime()), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Folders a person has never needed are created when they do.</summary>
    private async Task<FolderDto> RequireRoleAsync(AccountScope account, IReadOnlyList<FolderDto> known, string role, CancellationToken cancellationToken)
    {
        if (known.FirstOrDefault(folder => folder.Role == role) is { } existing)
        {
            return existing;
        }

        var path = await engine.RunAsync(account, JobPriority.Command, (store, _) =>
            store.CreateFolderAsync(null, char.ToUpperInvariant(role[0]) + role[1..], cancellationToken), cancellationToken);
        return (await LearnAsync(account, path, cancellationToken)).FirstOrDefault(folder => folder.Role == role)
            ?? throw new BackEndRefusedException($"The mail server has no folder for {role}.");
    }

    /// <summary>Reads a new folder at once, because messages keep their ids only on the way into a folder whose numbering is known.</summary>
    /// <returns>All folders of the account.</returns>
    private async Task<IReadOnlyList<FolderDto>> LearnAsync(AccountScope account, string path, CancellationToken cancellationToken)
    {
        await engine.RunAsync(account, JobPriority.Command, async (store, services) =>
        {
            var reader = new FolderReader(account);
            await reader.ListAsync(store, services, cancellationToken);
            await reader.ReadAsync(store, services, path, cancellationToken);
            return true;
        }, cancellationToken);
        return await folders.ListAsync(new(account.PrincipalId), [account.AccountId], cancellationToken);
    }

    internal static async Task StoreAsync(IServiceProvider services, AccountScope account, IReadOnlyList<FolderId> changed,
        Func<long, Task> work, CancellationToken cancellationToken)
    {
        await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken))
        {
            var changes = services.GetRequiredService<IChangeScopeRepository>();
            await work(await changes.AdvanceAsync(account, StateTypes.Message, cancellationToken));
            var change = await changes.AdvanceAsync(account, StateTypes.Folder, cancellationToken);
            var repository = services.GetRequiredService<IFolderRepository>();
            foreach (var id in changed)
            {
                if (await repository.FindAsync(new(account.PrincipalId), id, cancellationToken) is { Cursor.IsComplete: true })
                {
                    await repository.UpdateCountsAsync(account, id, null, null, change, cancellationToken);
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }

        await services.GetRequiredService<ChangePublisher>().PublishAsync(account, [StateTypes.Message, StateTypes.Folder], changed, null, cancellationToken);
    }

    private static MessageResult[] ToResults(MessageTargetDto[] chunk, FolderId? now) =>
        [.. chunk.Select(target => new MessageResult(target.Id.Value, now?.Value, target.FolderId.Value))];
}
