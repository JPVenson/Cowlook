using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Sharing;

/// <summary>Lets colleagues use mail folders, calendars, task lists and address books, and adds theirs. It keeps nothing: other programs change the same.</summary>
public interface ISharingService
{
    Task<SharingAnswer<FolderShareList>> ListAsync(FolderSummary folder);

    /// <param name="scope"><c>folder</c>, <c>below</c> or <c>mailbox</c>.</param>
    Task<SharingAnswer<FolderShareList>> ShareAsync(FolderSummary folder, string person, IReadOnlyList<string> rights, string scope);

    Task<SharingAnswer<FolderShareList>> UnshareAsync(FolderSummary folder, string person, string scope);

    Task<SharingAnswer<CalendarShareList>> ListAsync(Guid calendarId);

    Task<SharingAnswer<CalendarShareList>> ShareAsync(Guid calendarId, CalendarShareRequest request);

    Task<SharingAnswer<CalendarShareList>> UnshareAsync(Guid calendarId, string person);

    /// <summary>What a colleague lets this person see.</summary>
    Task<SharingAnswer<SharedCalendarList>> FindSharedAsync(Guid accountId, string owner);

    /// <summary>Adds a calendar of a colleague. The lists of calendars and tasks learn of it over the stream.</summary>
    Task<SharingAnswer<CalendarSummary>> AddSharedAsync(Guid accountId, string owner, string key);

    /// <summary>When people of the same mail server are busy.</summary>
    Task<SharingAnswer<BusyTimes>> FindBusyAsync(BusyQuery query);

    Task<SharingAnswer<AddressBookShareList>> ListBookSharesAsync(Guid bookId);

    Task<SharingAnswer<AddressBookShareList>> ShareBookAsync(Guid bookId, AddressBookShareRequest request);

    Task<SharingAnswer<AddressBookShareList>> UnshareBookAsync(Guid bookId, string person);

    /// <summary>What a colleague lets this person see.</summary>
    Task<SharingAnswer<SharedAddressBookList>> FindSharedBooksAsync(Guid accountId, string owner);

    /// <summary>Adds an address book of a colleague. The list of address books learns of it over the stream.</summary>
    Task<SharingAnswer<AddressBookSummary>> AddSharedBookAsync(Guid accountId, string owner, string key);
}
