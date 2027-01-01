using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

public sealed class InvitationService : IInvitationService
{
    /// <summary>Opening the last few messages again needs no request.</summary>
    private const int MaxCards = 50;

    private readonly IInvitationRepository _repository;
    private readonly ICalendarRepository _calendars;
    private readonly ClientSession _session;
    private readonly TimeProvider _clock;
    private readonly Dictionary<Guid, OpenInvitation> _cards = [];

    public InvitationService(IInvitationRepository repository, ICalendarRepository calendars, ILiveService live, ClientSession session, TimeProvider clock)
    {
        (_repository, _calendars, _session, _clock) = (repository, calendars, session, clock);
        live.ChangeReceived += Follow;
        session.Ended += _cards.Clear;
    }

    public event Action? Changed;

    public OpenInvitation Find(Guid messageId)
    {
        if (!_cards.TryGetValue(messageId, out var open))
        {
            MakeRoom();
            _cards[messageId] = open = new();
            _ = ReloadAsync(messageId);
        }
        else if (open is { IsOld: true, IsBusy: false })
        {
            _cards[messageId] = open = open with { IsOld = false };
            _ = ReloadAsync(messageId);
        }

        return open;
    }

    public async Task ReloadAsync(Guid messageId)
    {
        var before = _cards.GetValueOrDefault(messageId) ?? new();
        try
        {
            var card = await _repository.GetAsync(messageId, _clock.LocalTimeZone.Id, _session.Lifetime);
            if (card.ApplyOnOpen)
            {
                // Only an answer or a cancellation of somebody who takes part. Doing it twice changes nothing.
                card = await _repository.ApplyAsync(messageId, new(card.Method, _clock.LocalTimeZone.Id), _session.Lifetime);
                before = before with { WasApplied = true };
            }

            _cards[messageId] = before with { Card = card, HasError = false, Detail = null };
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            _cards[messageId] = before with { HasError = true };
        }

        Changed?.Invoke();
    }

    public Task RespondAsync(Guid messageId, string response) => ActAsync(messageId, hasAnswered: true,
        _ => _repository.RespondAsync(messageId, new(response, _clock.LocalTimeZone.Id), _session.Lifetime));

    public async Task<InvitationCard?> AnswerUnseenAsync(Guid messageId, string response)
    {
        MakeRoom();
        await ReloadAsync(messageId);
        if (_cards.GetValueOrDefault(messageId) is not { HasError: false, IsBusy: false, Card: { Method: "request", State: "new" or "current" or "updated" } card } || card.Actions?.Contains("respond") != true)
        {
            return null;
        }

        if (card.MyResponse is "accepted" or "tentative" or "declined")
        {
            // The same answer once more would only be another mail to the organiser. Another answer, or one to a changed meeting, is worth a look.
            return card.MyResponse == response && card.State == "current" ? card : null;
        }

        await RespondAsync(messageId, response);
        return _cards.GetValueOrDefault(messageId) is { HasError: false, HasAnswered: true } answered ? answered.Card : null;
    }

    public Task ApplyAsync(Guid messageId, string change) => ActAsync(messageId, hasAnswered: false,
        _ => _repository.ApplyAsync(messageId, new(change, _clock.LocalTimeZone.Id), _session.Lifetime));

    public Task RemoveAsync(Guid messageId) => ActAsync(messageId, hasAnswered: false, async card =>
    {
        if (card.EventId is { } eventId)
        {
            await _calendars.DeleteEventAsync(eventId, card.OccurrenceKey is null ? "all" : "this", card.OccurrenceKey, etag: null, _session.Lifetime);
        }

        return await _repository.GetAsync(messageId, _clock.LocalTimeZone.Id, _session.Lifetime);
    });

    private void MakeRoom()
    {
        if (_cards.Count > MaxCards)
        {
            _cards.Clear();
        }
    }

    private async Task ActAsync(Guid messageId, bool hasAnswered, Func<InvitationCard, Task<InvitationCard>> act)
    {
        if (_cards.GetValueOrDefault(messageId) is not { Card: { } card, IsBusy: false } before)
        {
            return;
        }

        _cards[messageId] = before with { IsBusy = true, HasError = false, Detail = null };
        Changed?.Invoke();
        try
        {
            _cards[messageId] = new(await act(card), WasApplied: before.WasApplied, HasAnswered: hasAnswered);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            _cards[messageId] = before with { HasError = true, Detail = (exception as ApiException)?.Problem?.Detail };
        }

        Changed?.Invoke();
    }

    /// <summary>What a card says about the calendar is only true until the calendar changes. It is read again when somebody looks at it.</summary>
    private void Follow(ChangeEvent change)
    {
        if (change.Type == StateTypes.Event)
        {
            foreach (var (id, _) in _cards.Where(entry => entry.Value is { IsBusy: false, Card: not null }).ToArray())
            {
                _cards[id] = _cards[id] with { IsOld = true };
            }

            Changed?.Invoke();
        }
    }
}
