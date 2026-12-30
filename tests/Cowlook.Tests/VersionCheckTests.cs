using System.Net;
using System.Net.Http.Headers;
using Cowlook.Core.Configuration;
using Cowlook.Server.Services.Operations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What the tags of the image say about newer versions, and how a registry is asked (D-117).</summary>
public sealed class VersionCheckTests : IDisposable
{
    private const string Tags = "https://registry.example/v2/owner/cowlook/tags/list?n=1000";
    private const string Realm = "https://tokens.example/token?service=registry&scope=repository%3Aowner%2Fcowlook%3Apull";

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly FakeRegistry _fake = new();
    private readonly ImageRegistry _registry;
    private readonly TestClock _clock = new();

    public VersionCheckTests() => _registry = new(_fake);

    public void Dispose() => _registry.Dispose();

    [Theory]
    [InlineData("ghcr.io/owner/cowlook", "ghcr.io/owner/cowlook", "https://ghcr.io/")]
    [InlineData("owner/cowlook", "docker.io/owner/cowlook", "https://registry-1.docker.io/")]
    [InlineData("cowlook", "docker.io/library/cowlook", "https://registry-1.docker.io/")]
    [InlineData("docker.io/owner/cowlook", "docker.io/owner/cowlook", "https://registry-1.docker.io/")]
    [InlineData("registry.example:5000/a/b/cow_look", "registry.example:5000/a/b/cow_look", "https://registry.example:5000/")]
    [InlineData("localhost/cowlook", "localhost/cowlook", "https://localhost/")]
    [InlineData("ghcr.io/owner/cowlook:1.0", null, null)]
    [InlineData("cowlook:1.0", null, null)]
    [InlineData("ghcr.io/owner/cowlook@sha256:00", null, null)]
    [InlineData("https://ghcr.io/owner/cowlook", null, null)]
    [InlineData("ghcr.io/Owner/cowlook", null, null)]
    [InlineData("ghcr.io/owner/../cowlook", null, null)]
    [InlineData("ghcr.io/owner/cowlook?x", null, null)]
    [InlineData("user@ghcr.io/cowlook", null, null)]
    [InlineData("ghcr.io/", null, null)]
    [InlineData("", null, null)]
    public void An_image_is_named_as_in_a_Compose_file(string text, string? name, string? address)
    {
        Assert.Equal(name is not null, ImageReference.TryParse(text, out var image));
        Assert.Equal((name, address), (image?.ToString(), image?.Address.AbsoluteUri));
    }

    [Theory]
    [InlineData("1.0.0-rc.2 0.9.9 1.0", null)]
    [InlineData("1.0.0 1.0", "1.0.0")]
    [InlineData("1.0.0 1.0.2 0.9.12", "1.0.2")]
    public void A_pre_release_is_older_than_its_release_and_no_tag_leads_there_by_itself(string tags, string? release)
    {
        var newer = NewerVersions.Find(tags.Split(' '), new(1, 0, 0), isPreRelease: true);
        Assert.Equal((null, release), (newer.Fix?.ToString(), newer.Release?.ToString()));
    }

    [Theory]
    [InlineData("1.0 1.0.0 0.9.9 latest", null, null)]
    [InlineData("1.0.2 1.0.10 1.0.9", "1.0.10", null)]
    [InlineData("1.1.0 1.0.1 2.0.0 1.12.3", "1.0.1", "2.0.0")]
    [InlineData("1.1 2 1.1.0-rc.1 v1.2.0 1.2.0.1 01.2.0 1.0.99999999999 fd90a94 1.2.0\n", null, null)]
    [InlineData("", null, null)]
    public void Only_three_numbers_are_a_version(string tags, string? fix, string? release)
    {
        var newer = NewerVersions.Find(tags.Split(' '), new(1, 0, 0));
        Assert.Equal((fix, release, fix is null && release is null), (newer.Fix?.ToString(), newer.Release?.ToString(), newer.IsNone));
    }

    [Fact]
    public async Task A_registry_gets_its_question_with_a_token_page_by_page()
    {
        _fake.Answers[Tags] = request => request.Headers.Authorization?.ToString() == "Bearer abc"
            ? Json("""{"name":"owner/cowlook","tags":["1.0.0","1.0"]}""", next: "</v2/owner/cowlook/tags/list?n=1000&last=1.0>; rel=\"next\"") : Challenge("https://tokens.example/token");
        _fake.Answers[Realm] = _ => Json("""{"token":"abc"}""");
        _fake.Answers[Tags + "&last=1.0"] = _ => Json("""{"tags":["1.0.1"]}""", next: "<https://elsewhere.example/v2/>; rel=\"next\"");
        Assert.Equal(["1.0.0", "1.0", "1.0.1"], await ListAsync());
        Assert.Equal([Tags, Realm, Tags, Tags + "&last=1.0"], _fake.Requests.Select(request => request.Address));

        // The token is for the registry alone, and nobody learns more than the name of the program.
        Assert.Equal([null, null, "Bearer abc", "Bearer abc"], _fake.Requests.Select(request => request.Authorization));
        Assert.All(_fake.Requests, request => Assert.Equal("cowlook", request.Agent));

        _fake.Answers[Tags] = _ => Json("""{"tags":null}""", next: "</v2/owner/cowlook/tags/list?n=1000>; rel=\"next\"");
        Assert.Empty(await ListAsync());
    }

    [Fact]
    public async Task What_goes_wrong_is_said_in_words_for_the_operator()
    {
        await AssertProblemAsync("registry.example has no public image owner/cowlook", _ => new(HttpStatusCode.NotFound));
        await AssertProblemAsync("registry.example answered with 500", _ => new(HttpStatusCode.InternalServerError));
        await AssertProblemAsync("registry.example answered with 302", _ => new(HttpStatusCode.Redirect));
        await AssertProblemAsync("registry.example gave an answer that is no list of tags", _ => new(HttpStatusCode.OK) { Content = new StringContent("<html>") });
        await AssertProblemAsync("registry.example gave an answer that is no list of tags", _ => Json("[]"));
        await AssertProblemAsync("registry.example does not answer in time", _ => throw new TaskCanceledException());
        await AssertProblemAsync("registry.example wants a sign-in for owner/cowlook", _ => new(HttpStatusCode.Unauthorized));
        await AssertProblemAsync("registry.example wants a sign-in for owner/cowlook", _ => Challenge("http://tokens.example/token"));

        // A private image: no token, or one that does not help.
        _fake.Answers[Realm] = _ => new(HttpStatusCode.Forbidden);
        await AssertProblemAsync("registry.example has no public image owner/cowlook", _ => Challenge("https://tokens.example/token"));
        _fake.Answers[Realm] = _ => Json("{}");
        await AssertProblemAsync("registry.example gives no access to owner/cowlook", _ => Challenge("https://tokens.example/token"));
        _fake.Answers[Realm] = _ => Json("""{"access_token":"abc"}""");
        await AssertProblemAsync("registry.example has no public image owner/cowlook", _ => Challenge("https://tokens.example/token"));

        async Task AssertProblemAsync(string message, Func<HttpRequestMessage, HttpResponseMessage> answer)
        {
            _fake.Answers[Tags] = answer;
            Assert.Equal(message, (await Assert.ThrowsAsync<HttpRequestException>(ListAsync)).Message);
        }
    }

    [Fact]
    public async Task The_status_tells_what_the_last_look_has_found_and_stays_healthy()
    {
        Assert.Equal((SystemCheck.Off, true), Describe(Create(isEnabled: false)));
        Assert.Equal((SystemCheck.Off, true), Describe(Create(hasImage: false)));
        using var check = Create();
        Assert.Equal((SystemCheck.Ok, true), Describe(check));

        _fake.Answers[Tags] = _ => new(HttpStatusCode.BadGateway);
        Assert.Equal(TimeSpan.FromHours(1), await check.LookAsync(_token));
        Assert.Equal(new("newer version", SystemCheck.Notice, "unknown: registry.example answered with 502"), check.Describe());

        // No answer, however strange, may stop the server.
        foreach (var strange in new[] { """{"tags":["1.0.0"],"tags":["1.0.1"]}""", "\0", "null", "" })
        {
            _fake.Answers[Tags] = _ => Json(strange);
            Assert.Equal(TimeSpan.FromHours(1), await check.LookAsync(_token));
            Assert.Equal(SystemCheck.Notice, check.Describe().State);
        }

        _fake.Answers[Tags] = _ => Json("""{"tags":["1.0.0"]}""");
        Assert.Equal(TimeSpan.FromDays(1), await check.LookAsync(_token));
        Assert.Equal(new("newer version", SystemCheck.Ok, "none at registry.example/owner/cowlook on 2026-12-27 12:00:00Z"), check.Describe());

        _fake.Answers[Tags] = _ => Json("""{"tags":["1.0.0","1.0.4","1.1.0"]}""");
        await check.LookAsync(_token);
        const string Newer = "1.0.4 corrects this version, get it with \"docker compose pull\" and \"docker compose up -d\"; "
            + "1.1.0 is a new version, for which the tag of the image in .env has to change (registry.example/owner/cowlook)";
        Assert.Equal(new("newer version", SystemCheck.Notice, Newer), check.Describe());

        // What is known stays known while the registry is silent.
        _fake.Answers[Tags] = _ => new(HttpStatusCode.BadGateway);
        await check.LookAsync(_token);
        Assert.Equal((SystemCheck.Notice, Newer, true), (check.Describe().State, check.Describe().Detail, check.Describe().IsHealthy));
    }

    private static (string State, bool IsHealthy) Describe(VersionCheck check)
    {
        var described = check.Describe();
        return (described.State, described.IsHealthy);
    }

    private static HttpResponseMessage Json(string text, string? next = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text, new MediaTypeHeaderValue("application/json")) };
        if (next is not null)
        {
            response.Headers.Add("Link", next);
        }

        return response;
    }

    private static HttpResponseMessage Challenge(string realm)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Add(new("Bearer", $"realm=\"{realm}\",service=\"registry\",scope=\"repository:somebody/else:push\""));
        return response;
    }

    private Task<IReadOnlyList<string>> ListAsync() => _registry.ListTagsAsync(new("registry.example", "owner/cowlook"), _token);

    private VersionCheck Create(bool isEnabled = true, bool hasImage = true) =>
        new(new(isEnabled, hasImage ? new("registry.example", "owner/cowlook") : null), _registry, _clock, NullLogger<VersionCheck>.Instance);

    private sealed class FakeRegistry : HttpMessageHandler
    {
        public Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> Answers { get; } = new(StringComparer.Ordinal);
        public List<(string Address, string? Authorization, string Agent)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var address = request.RequestUri!.AbsoluteUri;
            Requests.Add((address, request.Headers.Authorization?.ToString(), request.Headers.UserAgent.ToString()));
            return Task.FromResult(Answers[address](request));
        }
    }
}
