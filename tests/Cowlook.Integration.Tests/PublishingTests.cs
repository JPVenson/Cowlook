using System.Net;
using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

/// <summary>A calendar others read at a secret address, without a session (architecture/09, section 12.3).</summary>
public sealed class PublishingTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Others_see_as_much_as_the_owner_has_chosen()
    {
        using var client = await OpenAsync(server);
        Assert.Equal((true, false), (client.Calendar.CanPublish, client.Calendar.IsPublished));
        await client.CreateEventAsync(new(At("2027-01-04T10:00:00"), At("2027-01-04T11:00:00"), "Review", "Room 2", "Bring the plan", Categories: ["Travel"], Reminders: [new(MinutesBefore: 15)]));
        await client.CreateEventAsync(new(At("2027-01-05T10:00:00"), At("2027-01-05T11:00:00"), "Doctor", "Clinic", Classification: "private"));
        await client.CreateEventAsync(new(Day(2027, 1, 6), Day(2027, 1, 7), "Free day"));
        await client.CreateEventAsync(new(At("2020-01-04T10:00:00"), At("2020-01-04T11:00:00"), "Long over"));
        await client.CreateTaskAsync(new("A task"));
        Assert.Null((await client.GetAsync(Path(client), Contract.CalendarPublication)).Address);

        var everything = await PublishAsync(client, new("everything"));
        var text = await ReadAsync(everything);
        Assert.Contains("SUMMARY:Review", text, StringComparison.Ordinal);
        Assert.Contains("Room 2", text, StringComparison.Ordinal);
        Assert.Contains("SUMMARY:Free day", text, StringComparison.Ordinal);
        foreach (var hidden in new[] { "Doctor", "Clinic", "Long over", "A task", "VALARM", "Travel", "ORGANIZER" })
        {
            Assert.DoesNotContain(hidden, text, StringComparison.Ordinal);
        }

        Assert.Contains("SUMMARY:Busy", text, StringComparison.Ordinal);

        // The same address, but less behind it.
        var titles = await PublishAsync(client, new("titles"));
        Assert.Equal(everything.Address, titles.Address);
        text = await ReadAsync(titles);
        Assert.Contains("SUMMARY:Review", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Room 2", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Bring the plan", text, StringComparison.Ordinal);

        text = await ReadAsync(await PublishAsync(client, new("busy", "de")));
        Assert.DoesNotContain("Review", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Free day", text, StringComparison.Ordinal);
        Assert.Equal(2, text.Split("SUMMARY:Belegt").Length - 1);
        Assert.NotNull((await client.GetAsync(Path(client), Contract.CalendarPublication)).ReadAt);
        Assert.True((await client.GetAsync("calendars", Contract.CalendarListResponse)).Items.Single().IsPublished);
    }

    [Fact]
    public async Task An_address_that_was_taken_back_leads_nowhere()
    {
        using var client = await OpenAsync(server);
        var first = await PublishAsync(client, new("titles"));
        var second = await PublishAsync(client, new("titles", IsRenewed: true));
        Assert.NotEqual(first.Address, second.Address);
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync(first.Address!));
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(second.Address!));
        await client.DeleteAsync(Path(client));
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync(second.Address!));
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync("http://localhost:5000/publish/abc.ics"));
        Assert.False((await client.GetAsync("calendars", Contract.CalendarListResponse)).Items.Single().IsPublished);
    }

    [Fact]
    public async Task A_program_that_has_the_newest_version_gets_nothing_again()
    {
        using var client = await OpenAsync(server);
        var published = await PublishAsync(client, new("titles"));
        using var program = server.CreateClient(new() { BaseAddress = new("http://localhost:5000/") });
        using var first = await program.GetAsync(published.Address, _token);
        Assert.Equal(("text/calendar", null), (first.Content.Headers.ContentType!.MediaType, first.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies.First() : null));
        var etag = first.Headers.ETag!;
        Assert.Equal(HttpStatusCode.NotModified, await AgainAsync());
        await client.CreateEventAsync(new(At("2027-01-04T10:00:00"), At("2027-01-04T11:00:00"), "New"));
        Assert.Equal(HttpStatusCode.OK, await AgainAsync());

        async Task<HttpStatusCode> AgainAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, published.Address);
            request.Headers.IfNoneMatch.Add(etag);
            using var response = await program.SendAsync(request, _token);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task What_has_changed_on_a_phone_is_there_although_the_owner_is_not()
    {
        using var client = await OpenAsync(server);
        var published = await PublishAsync(client, new("titles"));
        await DavServer.Current.PutAsync(client.User.Address, await client.FindCalendarPathAsync() + "phone.ics", CalendarSamples.Event("phone", "From the phone"));
        Assert.Contains("From the phone", await ReadAsync(published), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nobody_publishes_or_withdraws_the_calendar_of_somebody_else()
    {
        using var ann = await OpenAsync(server);
        using var ben = await OpenAsync(server);
        var published = await PublishAsync(ann, new("titles"));
        using (var refused = await ben.SendAsync("PUT", Path(ann), new("everything"), Contract.CalendarPublicationRequest))
        {
            await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        using (var refused = await ben.Browser.DeleteAsync($"api/v1/{Path(ann)}", _token))
        {
            await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(published.Address!));
    }

    [Fact]
    public async Task Without_the_word_of_the_operator_nothing_is_published()
    {
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), null, ("Cowlook:Publishing:Calendars", "false"));
        using var client = await OpenAsync(host);
        Assert.False(client.Calendar.CanPublish);
        using var refused = await client.SendAsync("PUT", Path(client), new("busy"), Contract.CalendarPublicationRequest);
        await refused.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
    }

    private static string Path(GroupwareClient client) => $"calendars/{client.Calendar.Id}/publication";

    private static Task<CalendarPublication> PublishAsync(GroupwareClient client, CalendarPublicationRequest request) =>
        client.SendAsync("PUT", Path(client), request, Contract.CalendarPublicationRequest, Contract.CalendarPublication);

    private async Task<string> ReadAsync(CalendarPublication publication)
    {
        using var program = server.CreateClient(new() { BaseAddress = new("http://localhost:5000/") });
        var text = await program.GetStringAsync(publication.Address, _token);
        Assert.Equal(ParseStatus.Ok, server.Services.GetRequiredService<ICalendarObjectParser>().Parse(text, ParseLimits.Feed).Status);
        return text;
    }

    private async Task<HttpStatusCode> StatusOfAsync(string address)
    {
        using var program = server.CreateClient(new() { BaseAddress = new("http://localhost:5000/") });
        using var response = await program.GetAsync(address, _token);
        return response.StatusCode;
    }
}
