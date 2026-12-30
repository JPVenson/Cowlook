using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface ICalendarRepository
{
    Task<CalendarListResponse> ListAsync(CancellationToken cancellationToken);

    Task<CalendarSummary> CreateAsync(CalendarCreateRequest request, CancellationToken cancellationToken);

    Task<CalendarSummary> ChangeAsync(Guid id, CalendarChangeRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);

    Task<CalendarRefreshResponse> RefreshAsync(CancellationToken cancellationToken);

    /// <param name="start">Of the answer to the request before. 0 to begin.</param>
    Task<ImportResponse> ImportAsync(Guid id, byte[] file, string zone, int start, CancellationToken cancellationToken);

    /// <summary>Where the browser gets the calendar as a file.</summary>
    /// <summary>Whether others can read the calendar without signing in.</summary>
    Task<CalendarPublication> GetPublicationAsync(Guid calendarId, CancellationToken cancellationToken);

    Task<CalendarPublication> PublishAsync(Guid calendarId, CalendarPublicationRequest request, CancellationToken cancellationToken);

    Task WithdrawAsync(Guid calendarId, CancellationToken cancellationToken);

    string GetExportAddress(Guid id);

    string GetFileAddress(Guid eventId, string fileId);

    Task<CalendarSourceSummary> AddSourceAsync(CalendarSourceCreateRequest request, CancellationToken cancellationToken);

    Task<CalendarSourceSummary> ChangeSourceAsync(Guid id, CalendarSourceChangeRequest request, CancellationToken cancellationToken);

    Task DeleteSourceAsync(Guid id, CancellationToken cancellationToken);

    Task<EventWindow> QueryEventsAsync(EventQuery query, CancellationToken cancellationToken);

    Task<EventSearchResult> SearchEventsAsync(EventSearch search, CancellationToken cancellationToken);

    Task<EventDetail> GetEventAsync(Guid id, string? occurrenceKey, string zone, CancellationToken cancellationToken);

    Task<EventChangeResponse> CreateEventAsync(EventCreateRequest request, CancellationToken cancellationToken);

    /// <param name="etag">Refuses the change if the event has another version by now. Null applies it to whatever is there.</param>
    Task<EventChangeResponse> ChangeEventAsync(Guid id, EventChangeRequest request, string? etag, CancellationToken cancellationToken);

    Task DeleteEventAsync(Guid id, string scope, string? occurrenceKey, string? etag, CancellationToken cancellationToken);

    Task MoveEventAsync(Guid id, ItemMoveRequest request, CancellationToken cancellationToken);

    Task<EventChangeResponse> RespondAsync(Guid id, EventAnswerRequest request, CancellationToken cancellationToken);

    /// <summary>What can be booked for a meeting of this account.</summary>
    Task<RoomList> ListRoomsAsync(Guid accountId, CancellationToken cancellationToken);
}
