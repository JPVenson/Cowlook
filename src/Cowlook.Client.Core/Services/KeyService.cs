using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class KeyService : IKeyService
{
    private readonly IKeyRepository _repository;
    private readonly IReadingService _reading;
    private readonly ClientSession _session;

    public KeyService(IKeyRepository repository, IReadingService reading, ClientSession session)
    {
        (_repository, _reading, _session) = (repository, reading, session);
        session.Ended += () => (Items, IsLoaded, Problem) = ([], false, null);
    }

    public event Action? Changed;

    public IReadOnlyList<KeyInfo> Items { get; private set; } = [];
    public bool IsLoaded { get; private set; }
    public string? Problem { get; private set; }

    public Task LoadAsync() => ChangeAsync(_repository.ListAsync, changesMessages: false);

    public Task<bool> ImportOwnAsync(byte[] file, string password, string passphrase) => ChangeAsync(token => _repository.ImportAsync(new(file, password, passphrase), token));

    public Task<bool> ImportOthersAsync(byte[] file) => ChangeAsync(token => _repository.ImportAsync(new(file), token));

    public Task<bool> CreateAsync(string name, string address, string passphrase) => ChangeAsync(token => _repository.CreateAsync(new(name, address, passphrase), token));

    public Task<bool> UnlockAsync(Guid id, string passphrase) => ChangeAsync(token => _repository.UnlockAsync(id, passphrase, token));

    public Task<bool> LockAsync(Guid id) => ChangeAsync(token => _repository.LockAsync(id, token));

    public Task<bool> ConfirmAsync(Guid id, bool isConfirmed) => ChangeAsync(token => _repository.UpdateAsync(id, new(IsConfirmed: isConfirmed), token));

    public Task<bool> PublishAsync(Guid id, bool isPublished) => ChangeAsync(token => _repository.UpdateAsync(id, new(IsPublished: isPublished), token), changesMessages: false);

    public Task<bool> DeleteAsync(Guid id) => ChangeAsync(token => _repository.DeleteAsync(id, token));

    public Task<bool> AddFromMessageAsync(Guid messageId) => ChangeAsync(token => _repository.AddFromMessageAsync(messageId, token));

    public Task<bool> LookUpAsync(string address) => ChangeAsync(token => _repository.LookUpAsync(address, token));

    public async Task<KeyCheck?> CheckAsync(string from, IReadOnlyList<string> recipients)
    {
        try
        {
            return await _repository.CheckAsync(new(from, recipients), _session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // The server looks again when the message is sent, so nothing leaves without protection because of this.
            _session.EndIfRefused(exception);
            return null;
        }
    }

    public Task<KeyFile?> ExportPublicAsync(Guid id) => GetFileAsync(token => _repository.ExportPublicAsync(id, token));

    public Task<KeyFile?> ExportAsync(Guid id, string passphrase) => GetFileAsync(token => _repository.ExportAsync(id, passphrase, token));

    private async Task<KeyFile?> GetFileAsync(Func<CancellationToken, Task<KeyFile>> load)
    {
        KeyFile? file = null;
        await ChangeAsync(async token =>
        {
            file = await load(token);
            return new(Items);
        }, changesMessages: false);
        return file;
    }

    /// <param name="changesMessages">With other keys the same message can be read, or no longer, or its signature is judged in another way.</param>
    private async Task<bool> ChangeAsync(Func<CancellationToken, Task<KeyList>> change, bool changesMessages = true)
    {
        Problem = null;
        try
        {
            Items = (await change(_session.Lifetime)).Items;
            IsLoaded = true;
            if (changesMessages)
            {
                _reading.ForgetProtected();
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
