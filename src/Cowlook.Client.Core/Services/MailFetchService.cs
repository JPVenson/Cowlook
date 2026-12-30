using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class MailFetchService : IMailFetchService
{
    private readonly IMailFetchRepository _repository;
    private readonly IAccountService _accounts;
    private readonly ClientSession _session;

    public MailFetchService(IMailFetchRepository repository, IAccountService accounts, ClientSession session)
    {
        (_repository, _accounts, _session) = (repository, accounts, session);
        session.Ended += () => (Current, Problem) = (null, null);
    }

    public event Action? Changed;

    public bool IsOffered => Current is { } known && known.Sources.Count + known.Items.Count > 0;
    public MailFetchList? Current { get; private set; }
    public string? Problem { get; private set; }

    public Task LoadAsync() => RunAsync(_repository.ListAsync);

    public Task<bool> AddAsync(MailFetchRequest request) => RunAsync((account, token) => _repository.AddAsync(account, request, token));

    public Task<bool> ChangeAsync(int id, MailFetchPatch patch) => RunAsync((account, token) => _repository.ChangeAsync(account, id, patch, token));

    public Task<bool> DeleteAsync(int id) => RunAsync((account, token) => _repository.DeleteAsync(account, id, token));

    private async Task<bool> RunAsync(Func<Guid, CancellationToken, Task<MailFetchList>> work)
    {
        if (_accounts.Own is not { } own)
        {
            return false;
        }

        Problem = null;
        try
        {
            Current = await work(own.Id, _session.Lifetime);
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            Problem = (exception as ApiException)?.Problem?.Code ?? "";
            _session.EndIfRefused(exception);
            return false;
        }
        finally
        {
            Changed?.Invoke();
        }
    }
}
