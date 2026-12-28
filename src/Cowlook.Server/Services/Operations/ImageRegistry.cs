using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// Asks a container registry which tags an image has, as everybody may who can pull it. It says nothing about this installation and
/// has no password. The operator trusts the registry already, because the program itself comes from there.
/// </summary>
internal sealed partial class ImageRegistry : IDisposable
{
    private const int MaxPages = 20;
    private const int PageSize = 1000;

    private readonly HttpClient _http;

    /// <param name="handler">For tests, instead of the network.</param>
    public ImageRegistry(HttpMessageHandler? handler = null)
    {
        _http = new(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(10) })
        {
            Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 4 * 1024 * 1024
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("cowlook");
    }

    /// <exception cref="HttpRequestException">There is no answer that can be used. The message is for the operator.</exception>
    public async Task<IReadOnlyList<string>> ListTagsAsync(ImageReference image, CancellationToken cancellationToken)
    {
        var tags = new List<string>();
        AuthenticationHeaderValue? access = null;
        var next = new Uri(image.Address, $"v2/{image.Repository}/tags/list?n={PageSize}");
        for (var page = 0; next is not null && page < MaxPages; page++)
        {
            var response = await GetAsync(next, access, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized && access is null)
            {
                access = await GetAccessAsync(image, response, cancellationToken);
                response.Dispose();
                response = await GetAsync(next, access, cancellationToken);
            }

            using (response)
            {
                var answer = await ReadAsync(image, response, cancellationToken);
                tags.AddRange((answer["tags"] as JsonArray)?.OfType<JsonValue>().Select(tag => tag.ToString()) ?? []);
                next = FindNext(next, response);
            }
        }

        return tags;
    }

    public void Dispose() => _http.Dispose();

    /// <summary>Most registries want a token even from somebody who has no account, and say where to get it.</summary>
    private async Task<AuthenticationHeaderValue> GetAccessAsync(ImageReference image, HttpResponseMessage refusal, CancellationToken cancellationToken)
    {
        var challenge = refusal.Headers.WwwAuthenticate.FirstOrDefault(value => value.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase))?.Parameter ?? "";
        var values = ChallengePattern().Matches(challenge).DistinctBy(match => match.Groups[1].Value).ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value, StringComparer.OrdinalIgnoreCase);
        if (!Uri.TryCreate(values.GetValueOrDefault("realm"), UriKind.Absolute, out var realm) || realm.Scheme != Uri.UriSchemeHttps)
        {
            throw new HttpRequestException($"{image.Registry} wants a sign-in for {image.Repository}");
        }

        var address = new UriBuilder(realm)
        {
            Query = $"service={Uri.EscapeDataString(values.GetValueOrDefault("service") ?? "")}&scope={Uri.EscapeDataString($"repository:{image.Repository}:pull")}"
        }.Uri;
        using var response = await GetAsync(address, access: null, cancellationToken);
        var answer = await ReadAsync(image, response, cancellationToken);
        return (answer["token"] ?? answer["access_token"])?.ToString() is { Length: > 0 } token && !token.Any(char.IsControl)
            ? new("Bearer", token) : throw new HttpRequestException($"{image.Registry} gives no access to {image.Repository}");
    }

    private async Task<HttpResponseMessage> GetAsync(Uri address, AuthenticationHeaderValue? access, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Authorization = access;
        try
        {
            return await _http.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException($"{address.Host} does not answer in time", exception);
        }
    }

    private static async Task<JsonObject> ReadAsync(ImageReference image, HttpResponseMessage response, CancellationToken cancellationToken)
    {
        switch (response.StatusCode)
        {
            case HttpStatusCode.OK:
                break;
            case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound:
                // Which of the two it is, a registry does not tell strangers.
                throw new HttpRequestException($"{image.Registry} has no public image {image.Repository}");
            default:
                throw new HttpRequestException($"{image.Registry} answered with {(int)response.StatusCode}");
        }

        try
        {
            return await JsonNode.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken) as JsonObject
                ?? throw new HttpRequestException($"{image.Registry} gave an answer that is no list of tags");
        }
        catch (JsonException exception)
        {
            throw new HttpRequestException($"{image.Registry} gave an answer that is no list of tags", exception);
        }
    }

    /// <summary>The next page, if it is at the same host. The token is for nobody else.</summary>
    private static Uri? FindNext(Uri current, HttpResponseMessage response) =>
        response.Headers.TryGetValues("Link", out var links) && NextPattern().Match(string.Join(", ", links)) is { Success: true } match
            && Uri.TryCreate(current, match.Groups[1].Value, out var next) && next.GetLeftPart(UriPartial.Authority) == current.GetLeftPart(UriPartial.Authority) && next != current ? next : null;

    [GeneratedRegex(@"([a-z]+)=""([^""]*)""", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex ChallengePattern();

    [GeneratedRegex(@"<([^<>]*)>\s*;\s*rel=""?next""?", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex NextPattern();
}
