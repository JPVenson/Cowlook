using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class SenderService(ISenderRepository repository, ClientSession session) : ISenderService
{
    public event Action? Changed;

    public SenderOptions Options { get; private set; } = new([], [], [], CanType: false, []);
    public bool IsLoaded { get; private set; }
    public bool HasWriteError { get; private set; }
    public string? Problem { get; private set; }

    public Task LoadAsync() => IsLoaded ? Task.CompletedTask : ReloadAsync();

    public async Task ReloadAsync()
    {
        try
        {
            Options = await repository.GetAsync(session.Lifetime);
            IsLoaded = true;
            Changed?.Invoke();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // Writing works without the list. The next message asks again.
            session.EndIfRefused(exception);
        }
    }

    public bool IsKnown(string address, Guid accountId) => Find(address, accountId) is { Origin: "system" or "listed" } identity && identity.AccountId == accountId;

    public Identity? Find(string address, Guid? accountId = null) => Options.Identities.Where(identity => identity.Address.Equals(address, StringComparison.OrdinalIgnoreCase))
        .OrderByDescending(identity => identity.AccountId == accountId).FirstOrDefault();

    public Identity? FindProfile(string address, Guid accountId) => Options.Identities
        .Where(identity => identity.AccountId == accountId && identity.Origin is "system" or "user" && SenderPatterns.Covers(identity.Address, address))
        .MinBy(identity => identity.Address == "*" ? 2 : SenderPatterns.IsPattern(identity.Address) ? 1 : 0);

    public string? FindSignature(string address, Guid accountId, bool isReply)
    {
        var identity = FindProfile(address, accountId) ?? Options.Identities.FirstOrDefault(identity => identity.AccountId == accountId && identity.IsDefault);
        var id = isReply ? identity?.SignatureForReply : identity?.SignatureForNew;
        return Options.Signatures.FirstOrDefault(signature => signature.Id == id)?.Html;
    }

    public async Task<SenderVerdict> CheckAsync(Guid accountId, string address, bool isAgain = false)
    {
        try
        {
            return await repository.CheckAsync(accountId, address, isAgain, session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            session.EndIfRefused(exception);
            return new(address, "unknown", "check-unavailable");
        }
    }

    public async Task<PeopleList> FindPeopleAsync(string text, CancellationToken cancellationToken)
    {
        try
        {
            return await repository.FindPeopleAsync(text, cancellationToken);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // Suggestions are an extra. A typed address works without them.
            session.EndIfRefused(exception);
            return new([], []);
        }
    }

    public async Task ForgetPersonAsync(string address)
    {
        try
        {
            await repository.ForgetPersonAsync(address, session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            session.EndIfRefused(exception);
        }
    }

    public Task<bool> PutIdentityAsync(IdentityRequest identity) => ChangeAsync(token => repository.PutIdentityAsync(identity, token));

    public Task<bool> DeleteIdentityAsync(Guid id) => ChangeAsync(token => repository.DeleteIdentityAsync(id, token));

    public Task<bool> PutSignatureAsync(SignatureRequest signature) => ChangeAsync(token => repository.PutSignatureAsync(signature, token));

    public Task<bool> DeleteSignatureAsync(Guid id) => ChangeAsync(token => repository.DeleteSignatureAsync(id, token));

    public UploadTarget GetPictureTarget(string name) => repository.GetPictureTarget(name);

    private async Task<bool> ChangeAsync(Func<CancellationToken, Task<SenderOptions>> change)
    {
        (HasWriteError, Problem) = (false, null);
        try
        {
            Options = await change(session.Lifetime);
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            (HasWriteError, Problem) = (true, (exception as ApiException)?.Problem?.Code);
            session.EndIfRefused(exception);
            return false;
        }
        finally
        {
            Changed?.Invoke();
        }
    }
}
