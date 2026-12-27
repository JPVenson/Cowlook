using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Development;

/// <summary>Takes the place of a mail provider: messages live in memory, folders and their counts in the store.</summary>
internal sealed class DevelopmentMailboxService(
    IDevelopmentMailboxRepository mailbox,
    IAccountRepository accounts,
    IFolderRepository folders,
    IChangeScopeRepository changes,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IDevelopmentMailboxService
{
    private static readonly (string Name, string Role)[] Folders =
        [("Inbox", "inbox"), ("Sent", "sent"), ("Drafts", "drafts"), ("Trash", "trash"), ("Archive", "archive"), ("Junk", "junk")];

    public async Task PrepareAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        foreach (var account in await accounts.ListAsync(scope, cancellationToken))
        {
            await PrepareAsync(account.Scope, cancellationToken);
        }
    }

    public async Task<DemoWindow> QueryAsync(PrincipalScope scope, DemoQuery query, CancellationToken cancellationToken)
    {
        var folder = await RequireFolderAsync(scope, query.FolderId, cancellationToken);
        var messages = mailbox.Query(folder.AccountId, folder.Role!, query.Search, query.Filter);
        return new([.. messages.Select(message => new DemoMessage(message.Id, message.Sender, message.Address, message.Subject,
            Preview: message.Text.Split('\n', 2)[0], message.ReceivedAt, message.IsUnread, message.IsFlagged, message.Text,
            message.IsPinned, message.ConversationId))]);
    }

    public async Task<DemoMessageActionResult> ApplyAsync(
        PrincipalScope scope, DemoMessageAction action, CancellationToken cancellationToken)
    {
        var folder = await RequireFolderAsync(scope, action.FolderId, cancellationToken);
        var (changed, undoToken) = mailbox.Apply(folder.AccountId, folder.Role!, action.Ids, action.Action);
        await PrepareAsync(new AccountScope(scope.PrincipalId, folder.AccountId), cancellationToken);
        return new(changed, undoToken);
    }

    public async Task<DemoMessageActionResult> UndoAsync(
        PrincipalScope scope, DemoUndoAction action, CancellationToken cancellationToken)
    {
        var folder = await RequireFolderAsync(scope, action.FolderId, cancellationToken);
        var changed = mailbox.Undo(folder.AccountId, action.UndoToken);
        await PrepareAsync(new AccountScope(scope.PrincipalId, folder.AccountId), cancellationToken);
        return new(changed);
    }

    private async Task<FolderDto> RequireFolderAsync(PrincipalScope scope, Guid folderId, CancellationToken cancellationToken) =>
        await folders.FindAsync(scope, new(folderId), cancellationToken) ?? throw new ResourceNotFoundException("folder");

    private async Task PrepareAsync(AccountScope scope, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var change = await changes.AdvanceAsync(scope, ChangeTypes.Folder, cancellationToken);
        var stored = (await folders.ListAsync(new(scope.PrincipalId), [scope.AccountId], cancellationToken))
            .ToDictionary(folder => folder.Role!, StringComparer.Ordinal);

        var isChanged = false;
        var counts = new Dictionary<FolderId, FolderCountsDto>();
        foreach (var (sortOrder, (name, role)) in Folders.Index())
        {
            var count = mailbox.Count(scope.AccountId, role);
            if (!stored.TryGetValue(role, out var folder))
            {
                folders.Add(scope, new(FolderId.New(), RemoteKey: name, name, role, sortOrder, count, clock.GetUtcNow()), change);
                isChanged = true;
            }
            else if (count != new FolderCountsDto(folder.Total, folder.Unread))
            {
                counts.Add(folder.Id, count);
                isChanged = true;
            }
        }

        if (isChanged)
        {
            await folders.UpdateCountsAsync(scope, counts, change, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }
}
