using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

internal sealed class RoomService(OwnMailbox mailbox, IBroker broker) : IRoomService
{
    public async Task<RoomList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var (_, grantId) = await mailbox.FindAsync(scope, accountId, _ => true, cancellationToken);
        return new(await OwnMailbox.AskAsync(() => broker.ListRoomsAsync(grantId, cancellationToken)));
    }
}
