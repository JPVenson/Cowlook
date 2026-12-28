using Cowlook.Core.Calendar;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Servers;

/// <summary>The standard dialect against a real server.</summary>
[Trait("Category", "Server")]
public sealed class RadicaleTests : IDisposable
{
    private readonly TestServer _server = TestServer.Radicale();

    private ServerContract Contract => new(_server, "alice@example.test", "cowlook-dev-only");

    public void Dispose() => _server.Dispose();

    [Fact]
    public Task Calendars_are_created_renamed_and_deleted() => Contract.CalendarsAreManagedAsync();

    [Fact]
    public Task Events_are_written_with_preconditions() => Contract.EventsAreWrittenWithPreconditionsAsync();

    [Fact]
    public Task Resources_are_moved() => Contract.ResourcesAreMovedAsync();

    [Fact]
    public async Task An_address_book_is_made_once()
    {
        var contacts = _server.Open("alice@example.test", "cowlook-dev-only").Contacts;
        var id = Guid.NewGuid();
        var book = await contacts.CreateAddressBookAsync(id, "cowlook test", TestContext.Current.CancellationToken);
        Assert.Equal(("cowlook test", true), (book.Name, book.IsWritable));
        Assert.Equal(book.Key, (await contacts.CreateAddressBookAsync(id, "other", TestContext.Current.CancellationToken)).Key);

        // The interfaces have no way to delete it, because nobody needs one.
        using var client = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.Zero });
        client.DefaultRequestHeaders.Authorization = new("Basic", Convert.ToBase64String("alice@example.test:cowlook-dev-only"u8));
        using var response = await client.DeleteAsync(new Uri(_server.Options.BaseUrl, book.Key), TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode);
    }

    [Fact]
    public Task Changes_are_found_with_change_tokens() => Contract.ChangesAreFoundAsync();

    [Fact]
    public Task Ranges_are_queried() => Contract.RangesAreQueriedAsync();

    [Fact]
    public Task Tasks_are_written() => Contract.TasksAreWrittenAsync();

    [Fact]
    public Task Series_survive_the_server() => Contract.SeriesSurviveTheServerAsync();

    [Fact]
    public Task Contacts_are_written() => Contract.ContactsAreWrittenAsync();

    [Fact]
    public async Task The_account_is_discovered()
    {
        var info = await _server.Open("alice@example.test", "cowlook-dev-only").Calendars.GetInfoAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new(SchedulingMode.None, SchedulingMode.None), info.Scheduling);
        Assert.Equal(["alice@example.test"], info.UserAddresses);
        Assert.True(info.CanCreateCalendars);
    }
}
