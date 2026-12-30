using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class TemporaryAddressService : ITemporaryAddressService
{
    private readonly ITemporaryAddressRepository _repository;
    private readonly IAccountService _accounts;
    private readonly ClientSession _session;

    public TemporaryAddressService(ITemporaryAddressRepository repository, IAccountService accounts, ClientSession session)
    {
        (_repository, _accounts, _session) = (repository, accounts, session);
        session.Ended += () => (Items, Problem) = (null, null);
    }

    public event Action? Changed;

    public bool IsOffered => _accounts.Own?.Capabilities.TemporaryAddresses == true;
    public IReadOnlyList<TemporaryMailAddress>? Items { get; private set; }
    public string? Problem { get; private set; }

    public Task LoadAsync() => RunAsync(_repository.ListAsync);

    public Task<bool> AddAsync(string description, int? days) => RunAsync((account, token) => _repository.AddAsync(account, new(days, string.IsNullOrWhiteSpace(description) ? null : description.Trim()), token));

    public Task<bool> ExtendAsync(string address, int? days) => RunAsync((account, token) => _repository.ChangeAsync(account, address, new(days), token));

    public Task<bool> DeleteAsync(string address) => RunAsync((account, token) => _repository.DeleteAsync(account, address, token));

    private async Task<bool> RunAsync(Func<Guid, CancellationToken, Task<TemporaryAddressList>> work)
    {
        if (_accounts.Own is not { } own)
        {
            return false;
        }

        Problem = null;
        try
        {
            Items = (await work(own.Id, _session.Lifetime)).Items;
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
