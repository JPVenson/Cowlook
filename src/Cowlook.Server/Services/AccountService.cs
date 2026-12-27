using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

internal sealed class AccountService(IAccountRepository accounts) : IAccountService
{
    // No provider is connected yet (WP-107), so every capability is off.
    private static readonly CapabilitySet NoCapabilities = new(FreeFormFrom: false, WildcardIdentities: false,
        UserDefinedIdentities: false, SenderProbe: false, BodySearch: false, RawMessage: false, Archive: false, ReportJunk: false);

    public async Task<IReadOnlyList<AccountSummary>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        [.. (await accounts.ListAsync(scope, cancellationToken)).Select(account => new AccountSummary(
            account.Id.Value, account.BackEndId, account.BackEndType, account.Address, account.DisplayName,
            account.IsPrimary, Origin: "signIn", NoCapabilities, new ConnectionSummary(), new SyncSummary("stopped")))];
}
