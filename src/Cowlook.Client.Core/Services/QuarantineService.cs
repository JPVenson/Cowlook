using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class QuarantineService : IQuarantineService
{
    private readonly IQuarantineRepository _repository;
    private readonly IAccountService _accounts;
    private readonly ClientSession _session;

    public QuarantineService(IQuarantineRepository repository, IAccountService accounts, ClientSession session)
    {
        (_repository, _accounts, _session) = (repository, accounts, session);
        session.Ended += () => (Items, HasFailed) = (null, false);
    }

    public event Action? Changed;

    public bool IsOffered => _accounts.Own?.Capabilities.Quarantine == true;
    public IReadOnlyList<QuarantineItem>? Items { get; private set; }
    public bool HasFailed { get; private set; }

    public Task LoadAsync() => RunAsync(async (account, token) => Items = await _repository.ListAsync(account, token));

    public async Task<QuarantinePreview?> PreviewAsync(int id)
    {
        QuarantinePreview? preview = null;
        await RunAsync(async (account, token) => preview = await _repository.PreviewAsync(account, id, token));
        return preview;
    }

    public Task<int> ReleaseAsync(IReadOnlyCollection<int> ids) => ChangeAsync(ids, _repository.ReleaseAsync);

    public Task DeleteAsync(IReadOnlyCollection<int> ids) => ChangeAsync(ids, _repository.DeleteAsync);

    private async Task<int> ChangeAsync(IReadOnlyCollection<int> ids, Func<Guid, int, CancellationToken, Task> change)
    {
        var done = 0;
        foreach (var id in ids)
        {
            await RunAsync(async (account, token) =>
            {
                try
                {
                    await change(account, id, token);
                    done++;
                }
                catch (ApiException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
                {
                    // Somebody was faster, or mailcow has cleaned up. It is gone from here in any case.
                }

                Items = [.. (Items ?? []).Where(item => item.Id != id)];
            });
            if (HasFailed)
            {
                break;
            }
        }

        return done;
    }

    private async Task RunAsync(Func<Guid, CancellationToken, Task> work)
    {
        if (_accounts.Own is not { } own)
        {
            return;
        }

        try
        {
            await work(own.Id, _session.Lifetime);
            HasFailed = false;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasFailed = true;
            _session.EndIfRefused(exception);
        }

        Changed?.Invoke();
    }
}
