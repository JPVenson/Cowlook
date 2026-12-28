using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

/// <summary>Mail folders, calendars and task lists that several people use.</summary>
public interface ISharingRepository
{
    Task<FolderShareList> ListFolderSharesAsync(Guid folderId, CancellationToken cancellationToken);

    Task<FolderShareList> ShareFolderAsync(Guid folderId, FolderShareRequest request, CancellationToken cancellationToken);

    Task<FolderShareList> UnshareFolderAsync(Guid folderId, string person, string scope, CancellationToken cancellationToken);

    Task<CalendarShareList> ListCalendarSharesAsync(Guid calendarId, CancellationToken cancellationToken);

    Task<CalendarShareList> ShareCalendarAsync(Guid calendarId, CalendarShareRequest request, CancellationToken cancellationToken);

    Task<CalendarShareList> UnshareCalendarAsync(Guid calendarId, string person, CancellationToken cancellationToken);

    Task<SharedCalendarList> ListSharedAsync(Guid accountId, string owner, CancellationToken cancellationToken);

    Task<CalendarSummary> AddSharedAsync(SharedCalendarRequest request, CancellationToken cancellationToken);

    Task<BusyTimes> ListBusyAsync(BusyQuery query, CancellationToken cancellationToken);

    Task<AddressBookShareList> ListBookSharesAsync(Guid bookId, CancellationToken cancellationToken);

    Task<AddressBookShareList> ShareBookAsync(Guid bookId, AddressBookShareRequest request, CancellationToken cancellationToken);

    Task<AddressBookShareList> UnshareBookAsync(Guid bookId, string person, CancellationToken cancellationToken);

    Task<SharedAddressBookList> ListSharedBooksAsync(Guid accountId, string owner, CancellationToken cancellationToken);

    Task<AddressBookSummary> AddSharedBookAsync(SharedAddressBookRequest request, CancellationToken cancellationToken);
}
