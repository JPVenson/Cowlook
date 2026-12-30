using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

public sealed class RoomService : IRoomService
{
    private readonly ICalendarRepository _repository;
    private readonly IAccountService _accounts;
    private readonly ClientSession _session;
    private bool _isKnown;

    public RoomService(ICalendarRepository repository, IAccountService accounts, ClientSession session)
    {
        (_repository, _accounts, _session) = (repository, accounts, session);
        session.Ended += () => (Items, _isKnown) = ([], false);
    }

    public IReadOnlyList<BookableRoom> Items { get; private set; } = [];

    public async Task LoadAsync()
    {
        if (_isKnown || _accounts.Own is not { Capabilities.Calendar: true } own)
        {
            return;
        }

        _isKnown = true;
        try
        {
            Items = (await _repository.ListRoomsAsync(own.Id, _session.Lifetime)).Items;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _isKnown = false;
            _session.EndIfRefused(exception);
        }
    }
}
