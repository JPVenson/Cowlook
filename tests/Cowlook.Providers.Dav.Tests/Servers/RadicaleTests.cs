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
