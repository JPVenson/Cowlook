using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class DmarcService : IDmarcService
{
    private readonly IDmarcRepository _repository;
    private readonly ClientSession _session;
    private Guid _account;

    /// <summary>Somebody can choose something else before the first answer is there.</summary>
    private int _latest;

    public DmarcService(IDmarcRepository repository, ClientSession session)
    {
        (_repository, _session) = (repository, session);
        session.Ended += () => (Current, Problem, _account) = (null, null, Guid.Empty);
    }

    public event Action? Changed;

    public DmarcOverview? Current { get; private set; }
    public bool IsLoading { get; private set; }
    public string? Problem { get; private set; }

    public Task LoadAsync(Guid accountId, string? domain, int days) => RunAsync(accountId, token => _repository.GetAsync(accountId, domain, days, token));

    public Task<bool> SetUpAsync(Guid accountId, DmarcSetupRequest request) => RunAsync(accountId, token => _repository.SetUpAsync(accountId, request, token));

    public Task<bool> EndAsync(Guid accountId) => RunAsync(accountId, async token =>
    {
        await _repository.EndAsync(accountId, token);
        return await _repository.GetAsync(accountId, domain: null, days: 30, token);
    });

    private async Task<bool> RunAsync(Guid accountId, Func<CancellationToken, Task<DmarcOverview>> work)
    {
        var number = ++_latest;
        (Current, _account, Problem, IsLoading) = (_account == accountId ? Current : null, accountId, null, true);
        Changed?.Invoke();
        try
        {
            var result = await work(_session.Lifetime);
            if (number == _latest)
            {
                Current = result;
            }

            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            if (number == _latest)
            {
                Problem = (exception as ApiException)?.Problem?.Code ?? "";
            }

            return false;
        }
        finally
        {
            IsLoading = number != _latest && IsLoading;
            Changed?.Invoke();
        }
    }
}
