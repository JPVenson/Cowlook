using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services;

internal sealed class AccountService(IAccountRepository accounts, IMailboxEngine engine) : IAccountService
{
    public async Task<IReadOnlyList<AccountSummary>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        [.. (await accounts.ListAsync(scope, cancellationToken)).Select(account => (Account: account, Activity: engine.GetActivity(account.Id)))
            .Select(item => new AccountSummary(item.Account.Id.Value, item.Account.BackEndId, item.Account.BackEndType, item.Account.Address,
                item.Account.DisplayName, item.Account.IsPrimary, Origin: "signIn", new CapabilitySet(),
                new ConnectionSummary(item.Activity.Connection, item.Activity.Reason, Since: item.Activity.Since), new SyncSummary(item.Activity.Sync)))];
}
