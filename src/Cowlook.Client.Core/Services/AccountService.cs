using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class AccountService : IAccountService
{
    private const string Offline = "offline";

    private readonly IAccountRepository _repository;
    private readonly ClientSession _session;
    private readonly INavigator _navigator;

    public AccountService(IAccountRepository repository, ClientSession session, INavigator navigator)
    {
        (_repository, _session, _navigator) = (repository, session, navigator);
        session.Ended += () => (Accounts, Servers) = ([], []);
    }

    public event Action? Changed;

    public IReadOnlyList<AccountSummary> Accounts { get; private set; } = [];
    public AccountSummary? Own => Accounts is [var own, ..] ? own : null;
    public bool HasSeveral => Accounts.Count > 1;
    public IReadOnlyList<AccountSummary> WithRules => [.. Accounts.Where(account => account.Capabilities.Rules)];
    public IReadOnlyList<LinkableServer> Servers { get; private set; } = [];
    public string? LinkResult { get; set; }

    public AccountSummary? Find(Guid? accountId) => Accounts.FirstOrDefault(account => account.Id == accountId);

    public string NameIn(Guid accountId, string name) => Find(accountId) is { IsPrimary: false } account ? $"{name} ({account.Address})" : name;

    public bool HasRules(Guid? accountId) => Find(accountId) is { Capabilities.Rules: true };

    public void Show(IReadOnlyList<AccountSummary> accounts)
    {
        Accounts = accounts;
        Changed?.Invoke();
    }

    public Task ReloadAsync() => RunAsync(_repository.ListAsync);

    public async Task LoadServersAsync()
    {
        try
        {
            Servers = await _repository.ListServersAsync(_session.Lifetime);
            Changed?.Invoke();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // The page shows the accounts all the same.
            _session.EndIfRefused(exception);
        }
    }

    public Task<string?> LinkAsync(AccountLinkRequest request) => RunAsync(token => _repository.LinkAsync(request, token));

    public async Task<string?> AuthorizeAsync(string backEndId, Guid? accountId)
    {
        try
        {
            _navigator.Visit(await _repository.AuthorizeAsync(new(backEndId, accountId), _session.Lifetime));
            return null;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return (exception as ApiException)?.Problem?.Code ?? Offline;
        }
    }

    public Task<string?> SetPasswordAsync(Guid accountId, string password) => RunAsync(token => _repository.SetPasswordAsync(accountId, new(password), token));

    public Task<string?> UnlinkAsync(Guid accountId) => RunAsync(token => _repository.UnlinkAsync(accountId, token));

    private async Task<string?> RunAsync(Func<CancellationToken, Task<IReadOnlyList<AccountSummary>>> work)
    {
        try
        {
            Show(await work(_session.Lifetime));
            return null;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return (exception as ApiException)?.Problem?.Code ?? Offline;
        }
    }
}
