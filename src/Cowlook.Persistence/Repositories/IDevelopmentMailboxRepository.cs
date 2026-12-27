using Cowlook.Contracts;
using Cowlook.Core;

namespace Cowlook.Persistence.Repositories;

public interface IDevelopmentMailboxRepository
{
    DemoWindow Query(PrincipalScope scope, DemoQuery query);
    DemoMessageActionResult Apply(PrincipalScope scope, DemoMessageAction request);
    DemoMessageActionResult Undo(PrincipalScope scope, DemoUndoAction request);
}

public sealed class DevelopmentMailboxRepository(ICowlookRepository repository, DemoMailbox mailbox)
    : IDevelopmentMailboxRepository
{
    public DemoWindow Query(PrincipalScope scope, DemoQuery query)
    {
        var folder = repository.GetFolders(scope).SingleOrDefault(row => row.Id == query.FolderId)
            ?? throw new KeyNotFoundException("Unknown folder.");
        return mailbox.Query(folder.AccountId, folder.Role, query);
    }

    public DemoMessageActionResult Apply(PrincipalScope scope, DemoMessageAction request)
    {
        var folder = repository.GetFolders(scope).SingleOrDefault(row => row.Id == request.FolderId)
            ?? throw new KeyNotFoundException("Unknown folder.");
        var result = mailbox.ApplyActionWithUndo(folder.AccountId, folder.Role, request.Ids, request.Action);
        repository.RefreshDemoFolders(scope);
        return result;
    }

    public DemoMessageActionResult Undo(PrincipalScope scope, DemoUndoAction request)
    {
        var folder = repository.GetFolders(scope).SingleOrDefault(row => row.Id == request.FolderId)
            ?? throw new KeyNotFoundException("Unknown folder.");
        var changed = mailbox.UndoAction(folder.AccountId, request.UndoToken);
        repository.RefreshDemoFolders(scope);
        return new(changed);
    }
}
