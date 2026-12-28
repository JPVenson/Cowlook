using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Sharing;

public sealed class SharingService(ISharingRepository repository, ClientSession session) : ISharingService
{
    /// <summary>For a request that got no answer at all.</summary>
    public const string NoAnswer = "no-answer";

    public Task<SharingAnswer<FolderShareList>> ListAsync(FolderSummary folder) => AskAsync(token => repository.ListFolderSharesAsync(folder.Id, token));

    public Task<SharingAnswer<FolderShareList>> ShareAsync(FolderSummary folder, string person, IReadOnlyList<string> rights, string scope) =>
        AskAsync(token => repository.ShareFolderAsync(folder.Id, new(person, rights, scope), token));

    public Task<SharingAnswer<FolderShareList>> UnshareAsync(FolderSummary folder, string person, string scope) =>
        AskAsync(token => repository.UnshareFolderAsync(folder.Id, person, scope, token));

    public Task<SharingAnswer<CalendarShareList>> ListAsync(Guid calendarId) => AskAsync(token => repository.ListCalendarSharesAsync(calendarId, token));

    public Task<SharingAnswer<CalendarShareList>> ShareAsync(Guid calendarId, CalendarShareRequest request) =>
        AskAsync(token => repository.ShareCalendarAsync(calendarId, request, token));

    public Task<SharingAnswer<CalendarShareList>> UnshareAsync(Guid calendarId, string person) => AskAsync(token => repository.UnshareCalendarAsync(calendarId, person, token));

    public Task<SharingAnswer<SharedCalendarList>> FindSharedAsync(Guid accountId, string owner) => AskAsync(token => repository.ListSharedAsync(accountId, owner, token));

    public Task<SharingAnswer<CalendarSummary>> AddSharedAsync(Guid accountId, string owner, string key) =>
        AskAsync(token => repository.AddSharedAsync(new(accountId, owner, key), token));

    public Task<SharingAnswer<BusyTimes>> FindBusyAsync(BusyQuery query) => AskAsync(token => repository.ListBusyAsync(query, token));

    public Task<SharingAnswer<AddressBookShareList>> ListBookSharesAsync(Guid bookId) => AskAsync(token => repository.ListBookSharesAsync(bookId, token));

    public Task<SharingAnswer<AddressBookShareList>> ShareBookAsync(Guid bookId, AddressBookShareRequest request) => AskAsync(token => repository.ShareBookAsync(bookId, request, token));

    public Task<SharingAnswer<AddressBookShareList>> UnshareBookAsync(Guid bookId, string person) => AskAsync(token => repository.UnshareBookAsync(bookId, person, token));

    public Task<SharingAnswer<SharedAddressBookList>> FindSharedBooksAsync(Guid accountId, string owner) => AskAsync(token => repository.ListSharedBooksAsync(accountId, owner, token));

    public Task<SharingAnswer<AddressBookSummary>> AddSharedBookAsync(Guid accountId, string owner, string key) =>
        AskAsync(token => repository.AddSharedBookAsync(new(accountId, owner, key), token));

    private async Task<SharingAnswer<T>> AskAsync<T>(Func<CancellationToken, Task<T>> ask)
        where T : class
    {
        try
        {
            return new(await ask(session.Lifetime));
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            session.EndIfRefused(exception);
            return new(null, (exception as ApiException)?.Problem?.Code ?? NoAnswer);
        }
    }
}
