using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

internal sealed class TemporaryAddressService(
    IAccountRepository accounts, IAppPasswordRepository passwords, IAuditRepository audit, IUnitOfWork unitOfWork, IBroker broker, MailServers servers, TimeProvider clock) : ITemporaryAddressService
{
    public async Task<TemporaryAddressList> ListAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var (_, grantId) = await FindAsync(scope, accountId, cancellationToken);
        return ToList(await AskAsync(() => broker.ListTemporaryAddressesAsync(grantId, cancellationToken)));
    }

    public async Task<TemporaryAddressList> AddAsync(PrincipalScope scope, Guid accountId, TemporaryAddressRequest request, CancellationToken cancellationToken)
    {
        var (account, grantId) = await FindAsync(scope, accountId, cancellationToken);
        var before = (await AskAsync(() => broker.ListTemporaryAddressesAsync(grantId, cancellationToken))).Select(known => known.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = await AskAsync(() => broker.AddTemporaryAddressAsync(grantId, new(request.Days, string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim()), cancellationToken))
            ?? throw new RequestRefusedException(ProblemCodes.LimitExceeded);
        await NoteAsync(account, AuditEvents.TemporaryAddressAdded, string.Join(", ", all.Select(known => known.Address).Where(address => !before.Contains(address))));
        return ToList(all);
    }

    public async Task<TemporaryAddressList> ChangeAsync(PrincipalScope scope, Guid accountId, string address, TemporaryAddressRequest request, CancellationToken cancellationToken)
    {
        var (_, grantId) = await FindAsync(scope, accountId, cancellationToken);
        return await AskAsync(() => broker.ChangeTemporaryAddressAsync(grantId, address, new(request.Days), cancellationToken))
            ? await ListAsync(scope, accountId, cancellationToken) : throw new ResourceNotFoundException("address");
    }

    public async Task<TemporaryAddressList> DeleteAsync(PrincipalScope scope, Guid accountId, string address, CancellationToken cancellationToken)
    {
        var (account, grantId) = await FindAsync(scope, accountId, cancellationToken);
        if (await AskAsync(() => broker.DeleteTemporaryAddressAsync(grantId, address, cancellationToken)))
        {
            await NoteAsync(account, AuditEvents.TemporaryAddressDeleted, address);
        }

        return await ListAsync(scope, accountId, cancellationToken);
    }

    private static TemporaryAddressList ToList(IReadOnlyList<TemporaryAddress> addresses) =>
        new([.. addresses.Select(known => new TemporaryMailAddress(known.Address, known.Description, known.CreatedAt, known.EndsAt))]);

    /// <summary>Whoever asks later whose address that was finds it here, also when mailcow has forgotten it.</summary>
    private async Task NoteAsync(AccountScope account, string name, string address)
    {
        await using var transaction = await unitOfWork.BeginAsync(CancellationToken.None);
        audit.Add(new(clock.GetUtcNow(), name, PrincipalId: account.PrincipalId, AccountId: account.AccountId, Detail: address));
        await transaction.CommitAsync(CancellationToken.None);
    }

    private async Task<(AccountScope Account, string GrantId)> FindAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var account = (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId) ?? throw new ResourceNotFoundException("account");
        return account.BackEndId != servers.Own.Id || !servers.Own.Mailcow.OffersTemporaryAddresses ? throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount)
            : (account.Scope, (await passwords.FindAsync(account.Scope, cancellationToken))?.GrantId ?? throw new RequestRefusedException(ProblemCodes.AccessEnded));
    }

    private static async Task<T> AskAsync<T>(Func<Task<T>> ask)
    {
        try
        {
            return await ask();
        }
        catch (BrokerUnavailableException exception)
        {
            throw new BackEndUnavailableException("mailcow did not answer about temporary addresses.", exception);
        }
    }
}
