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

    public Task<AddressBookShareList> ListBookSharesAsync(Guid bookId, CancellationToken cancellationToken) =>
        api.GetAsync(BookRoute(bookId), CowlookJsonContext.Default.AddressBookShareList, cancellationToken);

    public Task<AddressBookShareList> ShareBookAsync(Guid bookId, AddressBookShareRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Put, BookRoute(bookId), request, CowlookJsonContext.Default.AddressBookShareRequest, CowlookJsonContext.Default.AddressBookShareList, cancellationToken);

    public Task<AddressBookShareList> UnshareBookAsync(Guid bookId, string person, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Delete, $"{BookRoute(bookId)}?person={Uri.EscapeDataString(person)}", body: null, CowlookJsonContext.Default.AddressBookShareList, cancellationToken);

    public Task<SharedAddressBookList> ListSharedBooksAsync(Guid accountId, string owner, CancellationToken cancellationToken) => api.GetAsync(
        $"{Routes.SharedAddressBooks}?accountId={accountId}&owner={Uri.EscapeDataString(owner)}", CowlookJsonContext.Default.SharedAddressBookList, cancellationToken);

    public Task<AddressBookSummary> AddSharedBookAsync(SharedAddressBookRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.SharedAddressBooks, request, CowlookJsonContext.Default.SharedAddressBookRequest, CowlookJsonContext.Default.AddressBookSummary, cancellationToken);

    private static string BookRoute(Guid id) => $"{Routes.AddressBooks}/{id}/{Routes.AddressBookShares}";

    private static string FolderRoute(Guid id) => $"{Routes.Folders}/{id}/{Routes.FolderShares}";

    private static string CalendarRoute(Guid id) => $"{Routes.Calendars}/{id}/{Routes.CalendarShares}";
}
