using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class CleanUpService : ICleanUpService
{
    private readonly ICleanUpRepository _repository;
    private readonly IMailRepository _mail;
    private readonly ClientSession _session;

    /// <summary>Somebody can choose another mailbox before the first one has answered.</summary>
    private Guid _wanted;

    public CleanUpService(ICleanUpRepository repository, IMailRepository mail, ClientSession session)
    {
        (_repository, _mail, _session) = (repository, mail, session);
        session.Ended += () => (Items, Newsletters, Problem) = (null, null, null);
    }

    public event Action? Changed;

    public IReadOnlyList<CleanUp>? Items { get; private set; }
    public IReadOnlyList<Newsletter>? Newsletters { get; private set; }
    public string? Problem { get; private set; }

    public Task LoadAsync(Guid accountId)
    {
        Items = null;
        return RunAsync(accountId, async token => (await _repository.ListAsync(accountId, token)).Items, items => Items = items);
    }

    public Task LoadNewslettersAsync(Guid accountId)
    {
        Newsletters = null;
        return RunAsync(accountId, async token => (await _repository.ListNewslettersAsync(accountId, token)).Items, items => Newsletters = items);
    }

    public Task<bool> AddAsync(Guid accountId, CleanUpRequest request) =>
        RunAsync(accountId, async token => (await _repository.AddAsync(accountId, request, token)).Items, items => Items = items);

    public Task<bool> DeleteAsync(Guid accountId, Guid id) =>
        RunAsync(accountId, async token => (await _repository.DeleteAsync(accountId, id, token)).Items, items => Items = items);

    public async Task<UnsubscribeOption?> FindWayOutAsync(Newsletter newsletter)
    {
        try
        {
            return (await _mail.GetBodyAsync(newsletter.LatestId, showRemote: false, asText: true, _session.Lifetime)).Info.Unsubscribe;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return null;
        }
    }

    private async Task<bool> RunAsync<T>(Guid accountId, Func<CancellationToken, Task<T>> work, Action<T> show)
    {
        (_wanted, Problem) = (accountId, null);
        try
        {
            var result = await work(_session.Lifetime);
            if (_wanted == accountId)
            {
                show(result);
            }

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
