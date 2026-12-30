using System.Net.Http.Json;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpCalendarRepository(ApiClient api) : ICalendarRepository
{
    public Task<CalendarListResponse> ListAsync(CancellationToken cancellationToken) =>
        api.GetAsync(Routes.Calendars, CowlookJsonContext.Default.CalendarListResponse, cancellationToken);

    public Task<CalendarSummary> CreateAsync(CalendarCreateRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.Calendars, request, CowlookJsonContext.Default.CalendarCreateRequest, CowlookJsonContext.Default.CalendarSummary, cancellationToken);

    public Task<CalendarSummary> ChangeAsync(Guid id, CalendarChangeRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Patch, $"{Routes.Calendars}/{id}", request, CowlookJsonContext.Default.CalendarChangeRequest, CowlookJsonContext.Default.CalendarSummary, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Delete, $"{Routes.Calendars}/{id}", cancellationToken);

    public Task<CalendarRefreshResponse> RefreshAsync(CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.CalendarRefresh, body: null, CowlookJsonContext.Default.CalendarRefreshResponse, cancellationToken);

    public Task<ImportResponse> ImportAsync(Guid id, byte[] file, string zone, int start, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Post,
        $"{Routes.Calendars}/{id}/{Routes.CalendarImport}?zone={Uri.EscapeDataString(zone)}&start={start}", new ByteArrayContent(file) { Headers = { ContentType = new("text/calendar") } },
        CowlookJsonContext.Default.ImportResponse, cancellationToken);

    public string GetFileAddress(Guid eventId, string fileId) => $"/{Routes.ApiPrefix}/{Routes.Events}/{eventId}/files/{fileId}";

    public Task<CalendarPublication> GetPublicationAsync(Guid calendarId, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Calendars}/{calendarId}/{Routes.CalendarPublication}", CowlookJsonContext.Default.CalendarPublication, cancellationToken);

    public Task<CalendarPublication> PublishAsync(Guid calendarId, CalendarPublicationRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Put, $"{Routes.Calendars}/{calendarId}/{Routes.CalendarPublication}", request, CowlookJsonContext.Default.CalendarPublicationRequest, CowlookJsonContext.Default.CalendarPublication, cancellationToken);

    public Task WithdrawAsync(Guid calendarId, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{Routes.Calendars}/{calendarId}/{Routes.CalendarPublication}", cancellationToken);

    public string GetExportAddress(Guid id) => $"/{Routes.ApiPrefix}/{Routes.Calendars}/{id}/export";

    public Task<CalendarSourceSummary> AddSourceAsync(CalendarSourceCreateRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.CalendarSources, request, CowlookJsonContext.Default.CalendarSourceCreateRequest, CowlookJsonContext.Default.CalendarSourceSummary, cancellationToken);

    public Task<CalendarSourceSummary> ChangeSourceAsync(Guid id, CalendarSourceChangeRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Patch, $"{Routes.CalendarSources}/{id}", request, CowlookJsonContext.Default.CalendarSourceChangeRequest, CowlookJsonContext.Default.CalendarSourceSummary,
        cancellationToken);

    public Task DeleteSourceAsync(Guid id, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Delete, $"{Routes.CalendarSources}/{id}", cancellationToken);

    public Task<EventWindow> QueryEventsAsync(EventQuery query, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.EventWindow, query, CowlookJsonContext.Default.EventQuery, CowlookJsonContext.Default.EventWindow, cancellationToken);

    public Task<EventSearchResult> SearchEventsAsync(EventSearch search, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.EventSearch, search, CowlookJsonContext.Default.EventSearch, CowlookJsonContext.Default.EventSearchResult, cancellationToken);

    public Task<EventDetail> GetEventAsync(Guid id, string? occurrenceKey, string zone, CancellationToken cancellationToken) => api.GetAsync(
        $"{Routes.Events}/{id}?zone={Uri.EscapeDataString(zone)}{Key(occurrenceKey)}", CowlookJsonContext.Default.EventDetail, cancellationToken);

    public Task<EventChangeResponse> CreateEventAsync(EventCreateRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.Events, request, CowlookJsonContext.Default.EventCreateRequest, CowlookJsonContext.Default.EventChangeResponse, cancellationToken);

    public Task<EventChangeResponse> ChangeEventAsync(Guid id, EventChangeRequest request, string? etag, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Patch, $"{Routes.Events}/{id}", JsonContent.Create(request, CowlookJsonContext.Default.EventChangeRequest), CowlookJsonContext.Default.EventChangeResponse,
        cancellationToken, etag);

    public Task DeleteEventAsync(Guid id, string scope, string? occurrenceKey, string? etag, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{Routes.Events}/{id}?scope={scope}{Key(occurrenceKey)}", etag, cancellationToken);

    public Task MoveEventAsync(Guid id, ItemMoveRequest request, CancellationToken cancellationToken) => api.PostAsync(
        $"{Routes.Events}/{id}/{Routes.EventMove}", request, CowlookJsonContext.Default.ItemMoveRequest, cancellationToken);

    public Task<EventChangeResponse> RespondAsync(Guid id, EventAnswerRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, $"{Routes.Events}/{id}/{Routes.EventRespond}", request, CowlookJsonContext.Default.EventAnswerRequest,
        CowlookJsonContext.Default.EventChangeResponse, cancellationToken);

    public Task<RoomList> ListRoomsAsync(Guid accountId, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Accounts}/{accountId}/{Routes.Rooms}", CowlookJsonContext.Default.RoomList, cancellationToken);

    private static string Key(string? occurrenceKey) => occurrenceKey is null ? "" : $"&occurrenceKey={Uri.EscapeDataString(occurrenceKey)}";
}
