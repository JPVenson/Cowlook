using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services;

internal sealed class AccountService(IAccountRepository accounts, IFolderRepository folders, IMessageRepository messages, IMailboxEngine engine, BackEndOptions backEnd) : IAccountService
{
    public async Task<IReadOnlyList<AccountSummary>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        [.. (await accounts.ListAsync(scope, cancellationToken)).Select(account => (Account: account, Activity: engine.GetActivity(account.Id)))
            .Select(item => new AccountSummary(item.Account.Id.Value, item.Account.BackEndId, item.Account.BackEndType, item.Account.Address,
                item.Account.DisplayName, item.Account.IsPrimary, Origin: "signIn", new CapabilitySet(),
                new ConnectionSummary(item.Activity.Connection, item.Activity.Reason, Since: item.Activity.Since), new SyncSummary(item.Activity.Sync),
                MailServerLinks.Create(backEnd, item.Account.Address)))];

    public async Task<MailboxStorage> GetStorageAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await FindAsync(scope, accountId, cancellationToken);
        var own = (await folders.ListAsync(scope, [account.AccountId], cancellationToken)).Where(folder => !folder.IsShared).Select(folder => folder.Id).ToHashSet();
        var sizes = await messages.ListSizesAsync(account, cancellationToken);
        var (used, limit) = await engine.RunAsync(account, JobPriority.Interactive, (store, _) => store.ReadQuotaAsync(CancellationToken.None), cancellationToken);
        return new(used, limit, [.. sizes.Where(size => own.Contains(size.Folder)).OrderByDescending(size => size.Bytes)
            .Select(size => new FolderStorage(size.Folder.Value, size.Messages, size.Bytes))]);
    }

    public async Task SynchroniseAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken) =>
        engine.RequestSync(await FindAsync(scope, accountId, cancellationToken), wantsFresh: true);

    private async Task<AccountScope> FindAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId)?.Scope ?? throw new ResourceNotFoundException("account");
}
