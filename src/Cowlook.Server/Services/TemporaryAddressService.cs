using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <remarks>The log keeps whose address one was, because mailcow forgets it.</remarks>
internal sealed class TemporaryAddressService(OwnMailbox mailbox, IBroker broker) : ITemporaryAddressService
{
    public async Task<TemporaryAddressList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var (_, grantId) = await mailbox.FindAsync(scope, accountId, IsOffered, cancellationToken);
        return ToList(await OwnMailbox.AskAsync(() => broker.ListTemporaryAddressesAsync(grantId, cancellationToken)));
    }

    public async Task<TemporaryAddressList> AddAsync(PrincipalScope scope, Guid accountId, TemporaryAddressRequest request, CancellationToken cancellationToken)
    {
        var (account, grantId) = await mailbox.FindAsync(scope, accountId, IsOffered, cancellationToken);
        var before = (await OwnMailbox.AskAsync(() => broker.ListTemporaryAddressesAsync(grantId, cancellationToken))).Select(known => known.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = await OwnMailbox.AskAsync(() => broker.AddTemporaryAddressAsync(grantId, new(request.Days, string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim()), cancellationToken))
            ?? throw new RequestRefusedException(ProblemCodes.LimitExceeded);
        await mailbox.NoteAsync(account, AuditEvents.TemporaryAddressAdded, string.Join(", ", all.Select(known => known.Address).Where(address => !before.Contains(address))));
        return ToList(all);
    }

    public async Task<TemporaryAddressList> ChangeAsync(PrincipalScope scope, Guid accountId, string address, TemporaryAddressRequest request, CancellationToken cancellationToken)
    {
        var (_, grantId) = await mailbox.FindAsync(scope, accountId, IsOffered, cancellationToken);
        return await OwnMailbox.AskAsync(() => broker.ChangeTemporaryAddressAsync(grantId, address, new(request.Days), cancellationToken))
            ? await ListAsync(scope, accountId, cancellationToken) : throw new ResourceNotFoundException("address");
    }

    public async Task<TemporaryAddressList> DeleteAsync(PrincipalScope scope, Guid accountId, string address, CancellationToken cancellationToken)
    {
        var (account, grantId) = await mailbox.FindAsync(scope, accountId, IsOffered, cancellationToken);
        if (await OwnMailbox.AskAsync(() => broker.DeleteTemporaryAddressAsync(grantId, address, cancellationToken)))
        {
            await mailbox.NoteAsync(account, AuditEvents.TemporaryAddressDeleted, address);
        }

        return await ListAsync(scope, accountId, cancellationToken);
    }

    private static TemporaryAddressList ToList(IReadOnlyList<TemporaryAddress> addresses) =>
        new([.. addresses.Select(known => new TemporaryMailAddress(known.Address, known.Description, known.CreatedAt, known.EndsAt))]);

    private static bool IsOffered(MailcowOptions options) => options.OffersTemporaryAddresses;
}
