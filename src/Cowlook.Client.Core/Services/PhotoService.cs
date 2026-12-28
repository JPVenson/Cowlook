using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class PhotoService : IPhotoService
{
    /// <summary>A phone that changes a hundred contacts causes one request.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    private readonly IContactRepository _repository;
    private readonly ClientSession _session;
    private readonly TimeProvider _clock;
    private Dictionary<string, string> _addresses = [];
    private int _turn;

    public PhotoService(IContactRepository repository, ILiveService live, ClientSession session, TimeProvider clock)
    {
        (_repository, _session, _clock) = (repository, session, clock);
        live.ChangeReceived += Follow;
        session.Ended += () => _addresses = [];
    }

    public event Action? Changed;

    public string? Find(string address) => _addresses.GetValueOrDefault(address.ToLowerInvariant());

    public async Task LoadAsync()
    {
        try
        {
            var photos = await _repository.ListPhotosAsync(_session.Lifetime);
            var found = photos.GroupBy(photo => photo.Address.ToLowerInvariant()).ToDictionary(group => group.Key, group => IPhotoService.AddressOf(group.First().ContactId, group.First().Etag));
            var isSame = found.Count == _addresses.Count && found.All(entry => _addresses.GetValueOrDefault(entry.Key) == entry.Value);
            _addresses = found;
            if (!isSame)
            {
                Changed?.Invoke();
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // Everybody has initials. The next change of a contact asks again.
            _session.EndIfRefused(exception);
        }
    }

    private void Follow(ChangeEvent change)
    {
        if (change.Type == StateTypes.Contact)
        {
            _ = WaitAsync(++_turn);
        }

        async Task WaitAsync(int turn)
        {
            await Task.Delay(SettleTime, _clock);
            if (turn == _turn)
            {
                await LoadAsync();
            }
        }
    }
}
