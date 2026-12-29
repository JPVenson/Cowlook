using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class NoticeService : INoticeService
{
    private readonly ISessionRepository _repository;

    public NoticeService(ISessionRepository repository, ClientSession session)
    {
        _repository = repository;
        session.Ended += () => Current = null;
    }

    public NoticeTargetResponse? Current { get; private set; }

    public async Task LoadAsync()
    {
        try
        {
            Current = await _repository.GetNoticesAsync(CancellationToken.None);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // The page says that it does not know, and asks again the next time.
        }
    }

    public async Task<bool> SetAsync(NoticeTargetRequest request)
    {
        try
        {
            Current = await _repository.SetNoticesAsync(request, CancellationToken.None);
            return Current.State == NoticeTargetStates.On;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            return false;
        }
    }

    public async Task RemoveAsync()
    {
        try
        {
            await _repository.RemoveNoticesAsync(CancellationToken.None);
            Current = Current is null ? null : Current with { State = NoticeTargetStates.Off };
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // The browser does not take any more, and the server learns that from the push service.
        }
    }

    public async Task<bool> TryAsync()
    {
        try
        {
            return (await _repository.TryNoticesAsync(CancellationToken.None)).IsTaken;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            return false;
        }
    }
}
