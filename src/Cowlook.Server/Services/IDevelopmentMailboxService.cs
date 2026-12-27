using Cowlook.Contracts;
using Cowlook.Core;
using Cowlook.Persistence.Repositories;

namespace Cowlook.Server.Services;

public interface IDevelopmentMailboxService
{
    DemoWindow Query(PrincipalScope scope, DemoQuery query);
    DemoMessageActionResult Apply(PrincipalScope scope, DemoMessageAction request);
    DemoMessageActionResult Undo(PrincipalScope scope, DemoUndoAction request);
}

public sealed class DevelopmentMailboxService(IDevelopmentMailboxRepository mailbox) : IDevelopmentMailboxService
{
    public DemoWindow Query(PrincipalScope scope, DemoQuery query) => mailbox.Query(scope, query);
    public DemoMessageActionResult Apply(PrincipalScope scope, DemoMessageAction request) => mailbox.Apply(scope, request);
    public DemoMessageActionResult Undo(PrincipalScope scope, DemoUndoAction request) => mailbox.Undo(scope, request);
}
