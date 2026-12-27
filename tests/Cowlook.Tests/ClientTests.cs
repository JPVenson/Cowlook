using System.Net;
using System.Net.Http.Json;
using Cowlook.Client.Core;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class ClientTests
{
    [Fact]
    public async Task A_slow_result_cannot_replace_a_newer_search_or_leave_an_old_message_visible()
    {
        var slow = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var http = new HttpClient(new SearchHandler(slow.Task)) { BaseAddress = new("http://localhost:5000/") };
        using var store = new MailStore(new MailApi(http), () => Assert.Fail("Unexpected session change"));
        await store.SelectFolderAsync(Guid.CreateVersion7());
        Assert.Single(store.Messages);
        var pending = store.SearchAsync("slow", "all");
        Assert.True(store.IsLoading);
        Assert.Empty(store.Messages);
        await store.SearchAsync("newer", "all");
        Assert.False(store.IsLoading);
        slow.SetResult(Result("slow"));
        await pending;
        Assert.Equal("newer", Assert.Single(store.Messages).Subject);
        await store.SearchAsync("error", "all");
        Assert.True(store.HasReadError);
        Assert.Empty(store.Messages);
        await store.SearchAsync("recovered", "all");
        Assert.False(store.HasReadError);
        Assert.Equal("recovered", Assert.Single(store.Messages).Subject);
    }

    [Fact]
    public void Browser_assemblies_have_no_transitive_server_dependencies()
    {
        var browser = typeof(Cowlook.Client.Routes).Assembly;
        var core = typeof(MailStore).Assembly;
        var contracts = typeof(ApiJson).Assembly;
        foreach (var assembly in new[] { browser, core, contracts })
        {
            foreach (var dependency in assembly.GetReferencedAssemblies())
            {
                var name = dependency.Name!;
                if (name.StartsWith("Cowlook.", StringComparison.Ordinal))
                {
                    Assert.True(name == "Cowlook.Contracts" || (assembly == browser && name == "Cowlook.Client.Core"), name);
                }
                if (assembly != browser)
                {
                    Assert.DoesNotContain("Microsoft.AspNetCore.Components", name);
                    Assert.DoesNotContain("Microsoft.JSInterop", name);
                }
            }
        }
    }

    private static HttpResponseMessage Result(string subject) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new DemoWindow(
            [new(Guid.CreateVersion7(), "A", "a@example.test", subject, "", DateTimeOffset.UnixEpoch, false, false, "Example")]),
            ApiJson.Default.DemoWindow)
    };

    private sealed class SearchHandler(Task<HttpResponseMessage> slow) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var query = await request.Content!.ReadFromJsonAsync(ApiJson.Default.DemoQuery, cancellationToken);
            return query!.Search switch
            {
                "slow" => await slow,
                "error" => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
                _ => Result(query.Search)
            };
        }
    }
}
