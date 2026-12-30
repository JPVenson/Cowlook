using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

/// <remarks>
/// What is flagged or pinned stays, because somebody wants to keep it. The trash and the junk folder are the exception, and there the time counts that
/// a message has been in the folder. By its own date, everything old would be gone for good the day after somebody has deleted it.
/// </remarks>
internal sealed class CleanUpService(
    ICleanUpRepository cleanUps, IAccountRepository accounts, IFolderRepository folders, IMessageRepository messages, IMessageActionService actions, IMailboxEngine engine, IUnitOfWork unitOfWork,
    CleanUpWorker worker, TimeProvider clock) : ICleanUpService
{
    private const int MostPerAccount = 200;
    private const int MostAtOnce = 20_000;
    private const int ChunkSize = 500;

    public async Task<CleanUpList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, accountId, cancellationToken);
        var known = (await folders.ListAsync(scope, [account.AccountId], cancellationToken)).Select(folder => folder.Id).ToHashSet();
        return new([.. (await cleanUps.ListAsync(account, cancellationToken)).Where(item => known.Contains(item.FolderId))
            .Select(item => new CleanUp(item.Id, item.FolderId.Value, item.Kind, item.Sender, item.Days, item.LastRunAt, item.Removed))]);
    }

    public async Task<CleanUpList> AddAsync(PrincipalScope scope, Guid accountId, CleanUpRequest request, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, accountId, cancellationToken);
        var folder = await folders.FindAsync(scope, new(request.FolderId), cancellationToken) is { IsSelectable: true, IsShared: false } found && found.AccountId == account.AccountId
            ? found : throw new ResourceNotFoundException("folder");
        var sender = string.IsNullOrWhiteSpace(request.Sender) ? null : request.Sender.Trim().ToLowerInvariant();
        if (folder.Role is FolderRoles.Drafts or FolderRoles.Snoozed || (sender is null ? request.Kind == CleanUpKinds.Newest : folder.Role is FolderRoles.Trash or FolderRoles.Junk))
        {
            throw new RequestRefusedException(ProblemCodes.BadRequest);
        }

        if (CountsFromArrival(folder, sender) && await FindStoredBeforeAsync(account, folder, clock.GetUtcNow(), cancellationToken) is null)
        {
            throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount);
        }

        if ((await cleanUps.ListAsync(account, cancellationToken)).Count >= MostPerAccount)
        {
            throw new RequestRefusedException(ProblemCodes.LimitExceeded);
        }

        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            await cleanUps.PutAsync(new(Guid.CreateVersion7(), account, folder.Id, request.Kind, sender, request.Days, clock.GetUtcNow()), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        worker.Wake();
        return await ListAsync(scope, accountId, cancellationToken);
    }

    public async Task<CleanUpList> DeleteAsync(PrincipalScope scope, Guid accountId, Guid id, CancellationToken cancellationToken)
    {
        await cleanUps.DeleteAsync(await FindAccountAsync(scope, accountId, cancellationToken), id, cancellationToken);
        return await ListAsync(scope, accountId, cancellationToken);
    }

    public async Task<int> RunAsync(CleanUpDto cleanUp, CancellationToken cancellationToken)
    {
        var scope = new PrincipalScope(cleanUp.Account.PrincipalId);
        var found = await folders.FindAsync(scope, cleanUp.FolderId, cancellationToken) is { IsSelectable: true, Cursor: not null } folder ? await FindAsync(scope, cleanUp, folder, cancellationToken) : [];
        foreach (var chunk in found.Take(MostAtOnce).Chunk(ChunkSize))
        {
            await actions.ApplyAsync(scope, new(new(MessageIds: [.. chunk.Select(id => id.Value)], SourceFolderId: cleanUp.FolderId.Value), new("delete")), cancellationToken);
        }

        await cleanUps.NoteRunAsync(cleanUp.Account, cleanUp.Id, clock.GetUtcNow(), Math.Min(found.Count, MostAtOnce), cancellationToken);
        return Math.Min(found.Count, MostAtOnce);
    }

    private static bool CountsFromArrival(FolderDto folder, string? sender) => sender is null && folder.Role is FolderRoles.Trash or FolderRoles.Junk;

    private async Task<IReadOnlyList<MessageId>> FindAsync(PrincipalScope scope, CleanUpDto cleanUp, FolderDto folder, CancellationToken cancellationToken)
    {
        var before = clock.GetUtcNow().AddDays(-cleanUp.Days);
        if (CountsFromArrival(folder, cleanUp.Sender))
        {
            return await FindStoredBeforeAsync(cleanUp.Account, folder, before, cancellationToken) is { Count: > 0 } uids
                ? [.. (await messages.FindByUidAsync(cleanUp.Account, folder.Id, uids, cancellationToken)).Values] : [];
        }

        var places = await messages.ListPlacesAsync(scope, [folder.Id], new(From: cleanUp.Sender, Before: cleanUp.Kind == CleanUpKinds.Older ? before : null), MessageSortKey.ReceivedAt, cancellationToken);
        var found = new List<MessageDto>();
        foreach (var chunk in places.Select(place => place.Id).Chunk(ChunkSize))
        {
            // The filter looks for a part of the address, so somebody with a longer one would be hit as well.
            found.AddRange((await messages.ListAsync(scope, chunk, cancellationToken))
                .Where(message => cleanUp.Sender is null || message.From?.Address.Equals(cleanUp.Sender, StringComparison.OrdinalIgnoreCase) == true));
        }

        return [.. found.OrderByDescending(message => message.ReceivedAt).ThenByDescending(message => message.Uid).Skip(cleanUp.Kind == CleanUpKinds.Newest ? 1 : 0)
            .Where(message => !message.IsFlagged && !message.IsPinned).Select(message => message.Id)];
    }

    /// <returns>Null if the server does not note when a message has come into a folder.</returns>
    private Task<IReadOnlyList<long>?> FindStoredBeforeAsync(AccountScope account, FolderDto folder, DateTimeOffset before, CancellationToken cancellationToken) =>
        engine.RunAsync(account, JobPriority.Fill, (store, _) => store.SearchStoredBeforeAsync(folder.Path, folder.Cursor?.UidValidity, before, CancellationToken.None), cancellationToken);

    private async Task<AccountScope> FindAccountAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId)?.Scope ?? throw new ResourceNotFoundException("account");
}
