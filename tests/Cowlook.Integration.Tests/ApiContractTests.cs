using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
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
public sealed class ApiContractTests(CowlookServer server)
{
    private const string Snapshot = "src/Cowlook.Contracts/openapi.v1.json";

    /// <summary>Routes without a typed client method yet, with the package that brings it.</summary>
    private static readonly Dictionary<string, string> UnusedRoutes = new()
    {
        [nameof(Routes.Session)] = "WP-106, periodic check of the session",
        [nameof(Routes.EndAllSessions)] = "WP-106, sign out everywhere",
        [nameof(Routes.Accounts)] = "WP-111, refresh of the account list",
        [nameof(Routes.ClientErrors)] = "WP-111, error reports"
    };

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_document_of_the_production_api_is_the_committed_one()
    {
        await using var production = server.StartAnother(await server.CreateDatabaseAsync(), null,
            ("environment", "Production"), ("Cowlook:Hosting:PublicUrl", "https://mail.example"));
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
        var routes = typeof(Routes).GetFields().Where(field => field.Name is not (nameof(Routes.ApiPrefix) or nameof(Routes.Login)))
            .ToDictionary(field => field.Name, field => $"/{Routes.ApiPrefix}/{field.GetRawConstantValue()}");
        Assert.Equal(routes.Values.Order(StringComparer.Ordinal),
            ApiDocument.Current.Operations.Select(operation => operation.Path).Distinct().Order(StringComparer.Ordinal));

        var client = string.Concat(Directory.EnumerateFiles(
            Path.Combine(RepositoryRoot(), "src/Cowlook.Client.Core/Repositories"), "*.cs").Select(File.ReadAllText));
        var unused = routes.Keys.Where(name => !client.Contains($"Routes.{name},", StringComparison.Ordinal));
        Assert.Equal(UnusedRoutes.Keys.Order(StringComparer.Ordinal), unused.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_endpoint_below_the_api_root_is_protected_and_limited()
    {
        var endpoints = server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.TrimStart('/').StartsWith("api", StringComparison.Ordinal)
                && endpoint.RoutePattern.RawText != "/api/{**path}").ToArray();
        Assert.Equal(ApiDocument.Current.Operations.Count, endpoints.Length);
        Assert.All(endpoints, endpoint =>
        {
            Assert.NotNull(endpoint.Metadata.GetMetadata<ApiEndpointAttribute>());
            var path = "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
            var method = Assert.Single(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods);
            var expected = path.EndsWith(Routes.ClientErrors, StringComparison.Ordinal) ? RateLimits.Diagnostics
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
                using var request = new HttpRequestMessage(new(operation.Method), operation.Path);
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
    public async Task Every_id_of_somebody_else_is_treated_like_an_unknown_one()
    {
        var (owner, caller) = (await TestUser.SignInAsync(server), await TestUser.SignInAsync(server));
        using var ownerBrowser = owner.OpenBrowser(server);
        using var callerBrowser = caller.OpenBrowser(server);
        var (foreign, own) = (await ReadIdsAsync(ownerBrowser), await ReadIdsAsync(callerBrowser));
        var before = await SnapshotAsync(ownerBrowser);
        var checkedIds = 0;
        foreach (var operation in ApiDocument.Current.Operations)
        {
            var ids = operation.Parameters.Concat(operation.BodyMembers).Where(member => ApiDocument.Operation.IsId(member.Schema));
            foreach (var (attacked, _) in ids)
            {
                // An id this test does not know fails with its name. Add where to find one in ReadIdsAsync.
                using var response = await SendAsync(callerBrowser, operation, name => (name == attacked ? foreign : own)[name]);
                if (attacked == "ids")
                {
                    // Messages of a batch fail one by one: nothing happens, and that is no error (D-121).
                    Assert.Equal(0, (await response.Content.ReadFromJsonAsync(
                        CowlookJsonContext.Default.DemoMessageActionResult, _token))!.Changed);
                }
                else
                {
                    await response.AssertProblemAsync(404, ProblemCodes.NotFound);
                }

                checkedIds++;
            }
        }

        Assert.Equal(5, checkedIds);
        Assert.Equal(before, await SnapshotAsync(ownerBrowser));
    }

    [Fact]
    public async Task Repeating_a_write_after_a_lost_answer_does_no_harm()
    {
        // The second answer may differ, the state may not. A new write needs an entry.
        var secondAnswer = new Dictionary<string, HttpStatusCode>
        {
            ["patchSettings"] = HttpStatusCode.OK,
            ["postSignOut"] = HttpStatusCode.Unauthorized,
            ["postEndAllSessions"] = HttpStatusCode.Unauthorized,
            ["postClientErrors"] = HttpStatusCode.NoContent,
            ["postDevelopmentMessageActions"] = HttpStatusCode.OK,
            ["postDevelopmentUndo"] = HttpStatusCode.OK
        };
        var writes = ApiDocument.Current.Operations.Where(operation => !operation.IsRead).ToArray();
        Assert.Equal(secondAnswer.Keys.Order(StringComparer.Ordinal), writes.Select(write => write.Id).Order(StringComparer.Ordinal));

        foreach (var write in writes)
        {
            var user = await TestUser.SignInAsync(server);
            using var browser = user.OpenBrowser(server);
            var ids = await ReadIdsAsync(browser);
            using var first = await SendAsync(browser, write, name => ids[name]);
            Assert.True(first.IsSuccessStatusCode, $"{write.Id}: {await first.Content.ReadAsStringAsync(_token)}");

            // The state is read by another browser of the same person, because this one may be signed out now.
            var witness = await user.SignInAgainAsync(server);
            using var witnessBrowser = witness.OpenBrowser(server);
            var once = await SnapshotAsync(witnessBrowser);
            using var second = await SendAsync(browser, write, name => ids[name]);
            Assert.Equal((write.Id, secondAnswer[write.Id]), (write.Id, second.StatusCode));
            Assert.Equal(once, await SnapshotAsync(witnessBrowser));
        }
    }

    /// <summary>Ids that belong to the user of a browser, by the name requests give them.</summary>
    private async Task<Dictionary<string, JsonNode>> ReadIdsAsync(HttpClient browser)
    {
        var folders = await browser.GetFromJsonAsync("api/v1/folders", CowlookJsonContext.Default.FolderListResponse, _token);
        var inbox = folders!.Items.Single(folder => folder.Role == "inbox");
        using var response = await browser.PostAsJsonAsync($"{Routes.ApiPrefix}/{Routes.DevelopmentMessages}",
            new DemoQuery(inbox.Id), CowlookJsonContext.Default.DemoQuery, _token);
        var window = await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.DemoWindow, _token);
        return new()
        {
            ["accountId"] = inbox.AccountId,
            ["folderId"] = inbox.Id,
            ["ids"] = new JsonArray(window!.Items[0].Id)
        };
    }

    /// <summary>Everything a person can see of their stored data.</summary>
    private async Task<string> SnapshotAsync(HttpClient browser) =>
        await browser.GetStringAsync("api/v1/folders", _token) + await browser.GetStringAsync("api/v1/settings", _token);

    /// <summary>Sends a valid request that is made up from the document alone.</summary>
    private async Task<HttpResponseMessage> SendAsync(HttpClient browser, ApiDocument.Operation operation, Func<string, JsonNode> idOf)
    {
        var query = operation.Parameters.Select(parameter =>
            $"{parameter.Name}={ValueOf(parameter.Name, parameter.Schema, idOf).ToJsonString().Trim('"')}");
        using var request = new HttpRequestMessage(new(operation.Method), $"{operation.Path}?{string.Join('&', query)}");
        if (operation.Body is not null)
        {
            var body = new JsonObject(operation.BodyMembers.Select(member =>
                KeyValuePair.Create(member.Name, (JsonNode?)ValueOf(member.Name, member.Schema, idOf))));
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        return await browser.SendAsync(request, _token);
    }

    private static JsonNode ValueOf(string name, JsonNode schema, Func<string, JsonNode> idOf)
    {
        if (ApiDocument.Operation.IsId(schema))
        {
            return idOf(name).DeepClone();
        }

        // Members of the settings document, whose values the schema does not list.
        JsonNode? known = name switch
        {
            "appearance" => new JsonObject { ["theme"] = "dark" },
            "general" => new JsonObject { ["language"] = "de" },
            "mail" => new JsonObject { ["list"] = new JsonObject { ["density"] = "compact" } },
            _ => null
        };
        return known ?? schema["enum"]?[0]?.DeepClone() ?? (schema["type"]!.ToJsonString().Contains("integer", StringComparison.Ordinal)
            ? JsonValue.Create(1) : JsonValue.Create("a"));
    }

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
