using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Somebody with calendars of their own, the browser they use, and the phone that uses the same server.</summary>
internal sealed class GroupwareClient(WebApplicationFactory<Program> server, TestUser user, HttpClient browser) : IDisposable
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    public TestUser User { get; } = user;

    public HttpClient Browser { get; } = browser;

    public CalendarSummary Calendar { get; private set; } = null!;

    /// <summary>Signs in somebody whose calendars and address books have been read.</summary>
    public static async Task<GroupwareClient> OpenAsync(WebApplicationFactory<Program> server)
    {
        var user = await TestUser.SignInAsync(server);
        await user.SynchronizeCalendarsAsync(server);
        var client = new GroupwareClient(server, user, user.OpenBrowser(server));
        client.Calendar = (await client.GetAsync("calendars", Contract.CalendarListResponse)).Items.Single();
        return client;
    }

    public void Dispose() => Browser.Dispose();

    public Task SynchronizeAsync() => User.SynchronizeCalendarsAsync(server);

    public async Task<T> GetAsync<T>(string path, JsonTypeInfo<T> type) => (await Browser.GetFromJsonAsync($"api/v1/{path}", type, _token))!;

    public Task<HttpResponseMessage> SendAsync<T>(string method, string path, T body, JsonTypeInfo<T> type, string? etag = null)
    {
        var request = new HttpRequestMessage(new(method), $"api/v1/{path}") { Content = JsonContent.Create(body, type) };
        if (etag is not null)
        {
            request.Headers.Add("If-Match", etag);
        }

        return Browser.SendAsync(request, _token);
    }

    public async Task<TAnswer> SendAsync<T, TAnswer>(string method, string path, T body, JsonTypeInfo<T> type, JsonTypeInfo<TAnswer> answer, string? etag = null)
    {
        using var response = await SendAsync(method, path, body, type, etag);
        return await ReadAsync(response, answer);
    }

    public async Task<TAnswer> ReadAsync<TAnswer>(HttpResponseMessage response, JsonTypeInfo<TAnswer> type)
    {
        var text = await response.Content.ReadAsStringAsync(_token);
        Assert.True(response.IsSuccessStatusCode, $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri}: {response.StatusCode} {text}");
        return JsonSerializer.Deserialize(text, type)!;
    }

    public async Task DeleteAsync(string path)
    {
        using var response = await Browser.DeleteAsync($"api/v1/{path}", _token);
        Assert.True(response.IsSuccessStatusCode, $"DELETE {path}: {response.StatusCode} {await response.Content.ReadAsStringAsync(_token)}");
    }

    public async Task<EventDetail> CreateEventAsync(EventDraft draft, string zone = "Europe/Berlin") => (await SendAsync("POST", "events",
        new EventCreateRequest(Guid.CreateVersion7(), Calendar.Id, draft, zone), Contract.EventCreateRequest, Contract.EventChangeResponse)).Event;

    public Task<EventChangeResponse> ChangeEventAsync(Guid id, EventChangeRequest request, string? etag = null) =>
        SendAsync("PATCH", $"events/{id}", request, Contract.EventChangeRequest, Contract.EventChangeResponse, etag);

    public Task<EventWindow> QueryAsync(string start, string end, string zone = "Europe/Berlin", bool includeDeclined = false) => SendAsync("POST", "events/query",
        new EventQuery(DateTimeOffset.Parse(start, System.Globalization.CultureInfo.InvariantCulture), DateTimeOffset.Parse(end, System.Globalization.CultureInfo.InvariantCulture), zone, null, includeDeclined),
        Contract.EventQuery, Contract.EventWindow);

    public Task<TaskDetail> CreateTaskAsync(TaskDraft draft) => SendAsync("POST", "tasks", new TaskCreateRequest(Guid.CreateVersion7(), Calendar.Id, draft), Contract.TaskCreateRequest, Contract.TaskDetail);

    public Task<TaskDetail> ChangeTaskAsync(Guid id, TaskChangeRequest request, string? etag = null) => SendAsync("PATCH", $"tasks/{id}", request, Contract.TaskChangeRequest, Contract.TaskDetail, etag);

    public Task<TaskWindow> QueryTasksAsync(TaskQuery query) => SendAsync("POST", "tasks/query", query, Contract.TaskQuery, Contract.TaskWindow);

    /// <summary>The text of an entry at the server.</summary>
    public async Task<string?> ReadRawAsync(Guid id)
    {
        foreach (var collection in await DavServer.Current.ListAsync(User.Address, $"{User.Address}/"))
        {
            if (await DavServer.Current.GetAsync(User.Address, $"{collection}{id}.ics") is { } text)
            {
                return text;
            }
        }

        return null;
    }

    /// <summary>The path of the default calendar at the server.</summary>
    public Task<string> FindCalendarPathAsync() => server.Services.InScopeAsync(User.Scope, async services =>
        (await services.GetRequiredService<ICalendarRepository>().ListAsync(User.Scope, _token)).Single(calendar => calendar.Id.Value == Calendar.Id).Listed.RemoteKey.TrimStart('/'));

    public Task<string> FindAddressBookPathAsync() => server.Services.InScopeAsync(User.Scope, async services =>
        (await services.GetRequiredService<IContactRepository>().ListBooksAsync(User.Scope, _token))[0].Listed.RemoteKey.TrimStart('/'));

    public static EventTime Day(int year, int month, int day) => new("date", Date: new DateOnly(year, month, day));

    public static EventTime At(string local, string zone = "Europe/Berlin") => new("zoned", local, zone);
}
