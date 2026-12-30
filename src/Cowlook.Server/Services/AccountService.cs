using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services;

internal sealed class AccountService(
    IAccountRepository accounts, IAccountCredentialRepository credentials, IFolderRepository folders, IMessageRepository messages, IMailboxEngine engine, MailServers servers) : IAccountService
{
    public async Task<IReadOnlyList<AccountSummary>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var entered = (await credentials.ListAsync(scope, cancellationToken)).ToDictionary(credential => credential.Account.AccountId);
        return [.. (await accounts.ListAsync(scope, cancellationToken)).Select(account => Describe(account, servers.Find(account.BackEndId), entered.GetValueOrDefault(account.Id)))];
    }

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

    private AccountSummary Describe(AccountDto account, BackEndOptions? server, AccountCredentialDto? entered)
    {
        var activity = engine.GetActivity(account.Id);
        var isOwn = account.BackEndId == servers.Own.Id;
        var remedy = server?.OAuth is null ? "enterPassword" : "redirect";
        var connection = isOwn ? new ConnectionSummary(activity.Connection, activity.Reason, Since: activity.Since)
            : server is null ? new("unavailable", "back-end-fault", "contactAdministrator")
            : entered is null ? new("attentionRequired", "credential-missing", remedy)
            : entered.RefusedAt is { } refusedAt ? new("attentionRequired", "credential-rejected", remedy, refusedAt)
            : new(activity.Connection, activity.Reason, Since: activity.Since);
        return new(account.Id.Value, account.BackEndId, account.BackEndType, account.Address, account.DisplayName, account.IsPrimary, account.IsPrimary ? "signIn" : "linked",
            new CapabilitySet(FreeFormFrom: server?.Identities.AllowFreeFormFrom == true, Rules: server?.Filters.Endpoint is not null, Calendar: server?.HasCalendars == true, Quarantine: isOwn && servers.Own.Mailcow.ShowsQuarantine,
                TemporaryAddresses: isOwn && servers.Own.Mailcow.OffersTemporaryAddresses, SpamFilter: isOwn && servers.Own.Mailcow.OffersSpamFilter),
            connection, new SyncSummary(activity.Sync), server is null ? new() : MailServerLinks.Create(server, account.Address), server?.DisplayName);
    }

    private async Task<AccountScope> FindAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId)?.Scope ?? throw new ResourceNotFoundException("account");
}
