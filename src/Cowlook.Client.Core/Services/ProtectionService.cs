using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class ProtectionService : IProtectionService
{
    private readonly IProtectionRepository _repository;
    private readonly IAccountService _accounts;
    private readonly ClientSession _session;

    public ProtectionService(IProtectionRepository repository, IAccountService accounts, ClientSession session)
    {
        (_repository, _accounts, _session) = (repository, accounts, session);
        session.Ended += () => (Current, Problem) = (null, null);
    }

    public event Action? Changed;

    public bool IsOffered => _accounts.Own?.Capabilities.SpamFilter == true;
    public MailProtection? Current { get; private set; }
    public string? Problem { get; private set; }

    public Task LoadAsync() => RunAsync(_repository.GetAsync);

    public Task<bool> ChangeAsync(MailProtectionPatch patch) => RunAsync((account, token) => _repository.ChangeAsync(account, patch, token));

    private async Task<bool> RunAsync(Func<Guid, CancellationToken, Task<MailProtection>> work)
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
