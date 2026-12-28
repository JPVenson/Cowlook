using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>
/// Rules for every endpoint (architecture/05, section 9.3). They walk through the OpenAPI document, so a new
/// endpoint is covered at once, or fails here until it is.
/// </summary>
public sealed partial class ApiContractTests(CowlookServer server)
{
    private const string Snapshot = "src/Cowlook.Contracts/openapi.v1.json";

    /// <summary>Routes without a typed client method yet, with the package that brings it.</summary>
    private static readonly Dictionary<string, string> UnusedRoutes = new()
    {
        [nameof(Routes.Session)] = "WP-106, periodic check of the session",
        [nameof(Routes.ClientErrors)] = "WP-111, error reports",
        [nameof(Routes.Calendars)] = "WP-409, list of calendars",
        [nameof(Routes.CalendarRefresh)] = "WP-409, list of calendars",
        [nameof(Routes.Events)] = "WP-406, calendar",
        [nameof(Routes.EventWindow)] = "WP-406, calendar",
        [nameof(Routes.EventMove)] = "WP-408, event form",
        [nameof(Routes.EventRespond)] = "WP-407, peek card",
        [nameof(Routes.Invitation)] = "WP-410, invitations",
        [nameof(Routes.InvitationRespond)] = "WP-410, invitations",
        [nameof(Routes.InvitationApply)] = "WP-410, invitations",
        [nameof(Routes.Reminders)] = "WP-411, reminders",
        [nameof(Routes.ReminderSnooze)] = "WP-411, reminders",
        [nameof(Routes.ReminderDismiss)] = "WP-411, reminders",
        [nameof(Routes.TaskLists)] = "to-do module",
        [nameof(Routes.Tasks)] = "to-do module",
        [nameof(Routes.TaskWindow)] = "to-do module",
        [nameof(Routes.TaskComplete)] = "to-do module",
        [nameof(Routes.TaskReopen)] = "to-do module",
        [nameof(Routes.TaskMove)] = "to-do module",
        [nameof(Routes.AddressBooks)] = "people module",
        [nameof(Routes.Contacts)] = "people module",
        [nameof(Routes.ContactWindow)] = "people module"
    };

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_document_of_the_production_api_is_the_committed_one()
    {
        await using var production = server.StartAnother(await server.CreateDatabaseAsync(), null, CowlookServer.ProductionSettings);
        await using var scope = production.Services.CreateAsyncScope();
        var document = await scope.ServiceProvider.GetRequiredKeyedService<IOpenApiDocumentProvider>(ApiDescription.DocumentName)
            .GetOpenApiDocumentAsync(_token);
        var actual = (await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, _token)).ReplaceLineEndings("\n") + "\n";
        Assert.DoesNotContain("development", actual, StringComparison.OrdinalIgnoreCase);

        var path = Path.Combine(RepositoryRoot(), Snapshot);
        if (Environment.GetEnvironmentVariable("COWLOOK_UPDATE_SNAPSHOTS") == "1")
        {
            await File.WriteAllTextAsync(path, actual, _token);
        }

        Assert.True(actual == await File.ReadAllTextAsync(path, _token),
            $"The API differs from {Snapshot}. If that is intended, run the tests with COWLOOK_UPDATE_SNAPSHOTS=1 and review the diff.");
    }

    [Fact]
    public void Every_route_constant_is_served_and_used_by_the_client()
    {
        var routes = typeof(Routes).GetFields().Where(field => field.Name is not (nameof(Routes.ApiPrefix) or nameof(Routes.Login) or nameof(Routes.SignedOut)))
            .ToDictionary(field => field.Name, field => $"/{Routes.ApiPrefix}/{field.GetRawConstantValue()}");
        var served = ApiDocument.Current.Operations.Select(operation => PathParameter().Replace(operation.Path, "")).Distinct().ToArray();
        Assert.All(served, path => Assert.Contains(routes.Values, route => path == route || path.EndsWith(route[$"/{Routes.ApiPrefix}".Length..], StringComparison.Ordinal)));
        Assert.All(routes.Values, route => Assert.Contains(served, path => path == route || path.EndsWith(route[$"/{Routes.ApiPrefix}".Length..], StringComparison.Ordinal)));

        // The document names the parameters, the constants do not.
        var client = string.Concat(Directory.EnumerateFiles(
            Path.Combine(RepositoryRoot(), "src/Cowlook.Client.Core/Repositories"), "*.cs").Select(File.ReadAllText));
        var unused = routes.Keys.Where(name => !Regex.IsMatch(client, $@"Routes\.{name}\b"));
        Assert.Equal(UnusedRoutes.Keys.Order(StringComparer.Ordinal), unused.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_endpoint_below_the_api_root_is_protected_and_limited()
    {
        var endpoints = server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.TrimStart('/').StartsWith("api", StringComparison.Ordinal)
                && endpoint.RoutePattern.RawText != "/api/{**path}" && endpoint.Metadata.GetMetadata<ContentEndpointAttribute>() is null).ToArray();
        Assert.Equal(ApiDocument.Current.Operations.Count, endpoints.Length);
        Assert.All(endpoints, endpoint =>
        {
            Assert.NotNull(endpoint.Metadata.GetMetadata<ApiEndpointAttribute>());
            var path = "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
            var method = Assert.Single(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods);
            var expected = path.EndsWith(Routes.ClientErrors, StringComparison.Ordinal) ? RateLimits.Diagnostics
                : path.EndsWith(Routes.DraftSend, StringComparison.Ordinal) ? RateLimits.Send
                : ApiDocument.Current.Find(method, path)!.IsRead ? RateLimits.Read : RateLimits.Write;
            Assert.Equal(expected, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
        });
    }

    [Fact]
    public async Task Every_endpoint_refuses_foreign_pages_missing_sessions_and_a_changed_principal()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        using var visitor = TestUser.OpenAnonymousBrowser(server);
        foreach (var operation in ApiDocument.Current.Operations)
        {
            await RefuseAsync(browser, 403, ProblemCodes.CsrfRejected, request => request.Headers.Remove("Sec-Fetch-Site"));
            await RefuseAsync(browser, 403, ProblemCodes.CsrfRejected, request => Replace(request, "Sec-Fetch-Site", "cross-site"));
            await RefuseAsync(browser, 403, ProblemCodes.CsrfRejected, request => request.Headers.Remove(ApiHeaders.Client));
            await RefuseAsync(browser, 409, ProblemCodes.PrincipalChanged,
                request => Replace(request, ApiHeaders.Principal, $"{Guid.CreateVersion7()}"));
            if (operation.NeedsSession)
            {
                var problem = await RefuseAsync(
                    visitor, 401, ProblemCodes.Unauthenticated, request => request.Headers.Add(ApiHeaders.Client, "tests"));
                Assert.Equal(SignInReasons.None, problem.Reason);
            }

            async Task<Problem> RefuseAsync(HttpClient caller, int status, string code, Action<HttpRequestMessage> spoil)
            {
                using var request = new HttpRequestMessage(new(operation.Method), ApiRequests.FillPath(operation.Path));
                foreach (var header in caller.DefaultRequestHeaders)
                {
                    request.Headers.Add(header.Key, header.Value);
                }

                spoil(request);

                // Without default headers, so that a removed one stays away.
                using var plain = server.CreateClient(new() { BaseAddress = caller.BaseAddress!, AllowAutoRedirect = false });
                using var response = await plain.SendAsync(request, _token);
                return await response.AssertProblemAsync(status, code);
            }
        }

        // None of the refused requests has ended the session or changed anything.
        Assert.Contains("\"explicitKeys\":[]", await browser.GetStringAsync("api/v1/settings", _token));

        static void Replace(HttpRequestMessage request, string name, string value)
        {
            request.Headers.Remove(name);
            request.Headers.Add(name, value);
        }
    }

    [Fact]
    public void Every_operation_has_a_request_and_a_second_answer()
    {
        Assert.Equal(ApiDocument.Current.Operations.Select(operation => operation.Id).Order(StringComparer.Ordinal), ApiRequests.All.Keys.Order(StringComparer.Ordinal));
        foreach (var operation in ApiDocument.Current.Operations)
        {
            var ids = operation.Parameters.Concat(operation.BodyMembers).Where(member => ApiDocument.Operation.IsId(member.Schema) && !member.Name.Contains("anchor", StringComparison.Ordinal));
            Assert.All(ids, id => Assert.True(ApiRequests.All[operation.Id].Text.Contains(id.Name, StringComparison.OrdinalIgnoreCase)
                || operation.Path.Contains($"{{{id.Name}}}", StringComparison.Ordinal), $"The request of {operation.Id} does not use {id.Name}."));
        }
    }

    [Fact]
    public async Task Every_id_of_somebody_else_is_treated_like_an_unknown_one()
    {
        var letter = MailServer.Letter("Private");
        var (owner, caller) = (await TestUser.SignInAsync(server, letter), await TestUser.SignInAsync(server, MailServer.Letter("Mine")));
        using var ownerBrowser = owner.OpenBrowser(server);
        using var callerBrowser = caller.OpenBrowser(server);
        var (foreign, own) = (await ApiRequests.ReadIdsAsync(ownerBrowser), await ApiRequests.ReadIdsAsync(callerBrowser));
        foreach (var (ids, user, browser) in new[] { (foreign, owner, ownerBrowser), (own, caller, callerBrowser) })
        {
            foreach (var (name, id) in await ApiRequests.FillCalendarsAsync(server, user, browser))
            {
                ids.Add(name, id);
            }
        }

        var before = await SnapshotAsync(ownerBrowser);
        var checkedIds = 0;
        foreach (var (operation, request) in ApiRequests.All)
        {
            foreach (var attacked in ApiRequests.IdsOf(request))
            {
                using var response = await callerBrowser.SendPatientlyAsync(() => ApiRequests.Create(request, name => (name == attacked ? foreign : own)[name]));
                if (request.IgnoresUnknown && response.StatusCode != HttpStatusCode.NotFound)
                {
                    // Nothing happens, and that is no error (D-121).
                    Assert.True(response.IsSuccessStatusCode, $"{operation}: {response.StatusCode}");
                    Assert.DoesNotContain("Private", await response.Content.ReadAsStringAsync(_token), StringComparison.Ordinal);
                }
                else if (request.ValidatedId == attacked)
                {
                    await response.AssertProblemAsync(400, ProblemCodes.ValidationFailed);
                }
                else
                {
                    Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{operation} with a foreign {attacked}: {response.StatusCode}");
                    await response.AssertProblemAsync(404, ProblemCodes.NotFound);
                }

                checkedIds++;
            }
        }

        Assert.True(checkedIds > 10);
        await owner.SynchronizeAsync(server);
        await owner.SynchronizeCalendarsAsync(server);
        Assert.Equal(before, await SnapshotAsync(ownerBrowser));
    }

    [Fact]
    public async Task Repeating_a_write_after_a_lost_answer_does_no_harm()
    {
        await Task.WhenAll(ApiRequests.All.Where(entry => entry.Value.SecondAnswer is not null).Select(async entry =>
        {
            var (operation, request) = entry;
            var user = await TestUser.SignInAsync(server, MailServer.Letter("One"), MailServer.Letter("Two"));
            using var browser = user.OpenBrowser(server);
            var ids = await ApiRequests.ReadIdsAsync(browser);
            foreach (var (name, id) in ApiRequests.NeedsCalendars(request) ? await ApiRequests.FillCalendarsAsync(server, user, browser) : [])
            {
                ids.Add(name, id);
            }

            using var first = await browser.SendPatientlyAsync(() => ApiRequests.Create(request, name => ids[name]));
            Assert.True(first.IsSuccessStatusCode, $"{operation}: {await first.Content.ReadAsStringAsync(_token)}");

            // The state is read by another browser of the same person, because this one may be signed out now.
            var witness = await user.SignInAgainAsync(server);
            using var witnessBrowser = witness.OpenBrowser(server);
            var once = request.IsSessionOver ? "" : await ReadAsync();
            using var second = await browser.SendPatientlyAsync(() => ApiRequests.Create(request, name => ids[name]));
            Assert.Equal((operation, request.SecondAnswer), (operation, second.StatusCode));
            var twice = request.IsSessionOver ? "" : await ReadAsync();
            Assert.True(once == twice, $"{operation} has changed something the second time:\n{once}\n---\n{twice}");

            async Task<string> ReadAsync()
            {
                await user.SynchronizeAsync(server);
                await user.SynchronizeCalendarsAsync(server);
                return await SnapshotAsync(witnessBrowser);
            }
        }));
    }

    /// <summary>Everything a person can see of their stored data.</summary>
    private async Task<string> SnapshotAsync(HttpClient browser)
    {
        var folders = (await browser.GetFromJsonAsync("api/v1/folders", CowlookJsonContext.Default.FolderListResponse, _token))!.Items
            .Where(folder => folder.Role != "drafts").ToArray(); // Copies of drafts arrive there by themselves, half a minute after the last change.
        var messages = new List<string>();
        foreach (var folder in folders)
        {
            using var response = await browser.PostAsJsonAsync($"{Routes.ApiPrefix}/{Routes.MessageWindow}", new MessageQuery(new([folder.Id])), CowlookJsonContext.Default.MessageQuery, _token);
            var window = (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.MessageWindow, _token))!;
            messages.AddRange(window.Items.Select(row => $"{folder.Name}: {row.Message.Subject} {row.Message.IsUnread} {row.Message.IsFlagged}"));
        }

        return string.Join('\n', folders.Select(folder => $"{folder.Name} {folder.ParentId} {folder.Total} {folder.Unread}").Order(StringComparer.Ordinal).Concat(messages))
            + await browser.GetStringAsync("api/v1/settings", _token) + await SnapshotCalendarsAsync(browser);
    }

    /// <summary>Calendars, events, tasks and contacts of a person, without versions and times of the last look.</summary>
    private async Task<string> SnapshotCalendarsAsync(HttpClient browser)
    {
        var result = new System.Text.StringBuilder();
        foreach (var (path, body) in new[]
        {
            ("calendars", null), ("address-books", null), ("events/query", """{"start":"2026-06-01T00:00:00Z","end":"2027-07-01T00:00:00Z","zone":"UTC","includeDeclined":true}"""),
            ("tasks/query", """{"today":"2026-12-28","status":"any"}"""), ("contacts/query", "{}")
        })
        {
            using var response = body is null ? await browser.GetAsync($"api/v1/{path}", _token) : await browser.PostAsync($"api/v1/{path}", HttpAssertions.Json(body), _token);
            result.AppendLine(ChangingMember().Replace(await response.Content.ReadAsStringAsync(_token), ""));
        }

        return result.ToString();
    }

    [GeneratedRegex("""\"(checkedAt|state|etag|completedAt)\":"(\\"|[^"])*",?""")]
    private static partial Regex ChangingMember();

    [GeneratedRegex(@"/\{[^}]+\}")]
    private static partial Regex PathParameter();

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Cowlook.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}
