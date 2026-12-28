using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpSharingRepository(ApiClient api) : ISharingRepository
{
    public Task<FolderShareList> ListFolderSharesAsync(Guid folderId, CancellationToken cancellationToken) =>
        api.GetAsync(FolderRoute(folderId), CowlookJsonContext.Default.FolderShareList, cancellationToken);

    public Task<FolderShareList> ShareFolderAsync(Guid folderId, FolderShareRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Put, FolderRoute(folderId), request, CowlookJsonContext.Default.FolderShareRequest, CowlookJsonContext.Default.FolderShareList, cancellationToken);

    public Task<FolderShareList> UnshareFolderAsync(Guid folderId, string person, string scope, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Delete, $"{FolderRoute(folderId)}?person={Uri.EscapeDataString(person)}&scope={scope}", body: null, CowlookJsonContext.Default.FolderShareList, cancellationToken);

    public Task<CalendarShareList> ListCalendarSharesAsync(Guid calendarId, CancellationToken cancellationToken) =>
        api.GetAsync(CalendarRoute(calendarId), CowlookJsonContext.Default.CalendarShareList, cancellationToken);

    public Task<CalendarShareList> ShareCalendarAsync(Guid calendarId, CalendarShareRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Put, CalendarRoute(calendarId), request, CowlookJsonContext.Default.CalendarShareRequest, CowlookJsonContext.Default.CalendarShareList, cancellationToken);

    public Task<CalendarShareList> UnshareCalendarAsync(Guid calendarId, string person, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Delete, $"{CalendarRoute(calendarId)}?person={Uri.EscapeDataString(person)}", body: null, CowlookJsonContext.Default.CalendarShareList, cancellationToken);

    public Task<SharedCalendarList> ListSharedAsync(Guid accountId, string owner, CancellationToken cancellationToken) => api.GetAsync(
        $"{Routes.SharedCalendars}?accountId={accountId}&owner={Uri.EscapeDataString(owner)}", CowlookJsonContext.Default.SharedCalendarList, cancellationToken);

    public Task<CalendarSummary> AddSharedAsync(SharedCalendarRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.SharedCalendars, request, CowlookJsonContext.Default.SharedCalendarRequest, CowlookJsonContext.Default.CalendarSummary, cancellationToken);

    public Task<BusyTimes> ListBusyAsync(BusyQuery query, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.BusyTimes, query, CowlookJsonContext.Default.BusyQuery, CowlookJsonContext.Default.BusyTimes, cancellationToken);

    private static string FolderRoute(Guid id) => $"{Routes.Folders}/{id}/{Routes.FolderShares}";

    private static string CalendarRoute(Guid id) => $"{Routes.Calendars}/{id}/{Routes.CalendarShares}";
}
