using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace Cowlook.Integration.Tests;

/// <summary>
/// Stands in for the sign-in service of Microsoft, as its documentation describes it: codes count once and only with their proof, a token is
/// good for one service, and a refresh token is used up by its use.
/// </summary>
internal sealed class IdentityServer : IAsyncDisposable
{
    public const string ClientId = "cowlook-tests";
    public const string Secret = "secret of the application";
    private static readonly int[] Codes = [70008];
    private readonly ConcurrentDictionary<string, (string Address, string Challenge, string Return, string Scope)> _codes = new();
    private readonly ConcurrentDictionary<string, string> _refreshTokens = new();
    private readonly ConcurrentDictionary<string, (string Address, string Scope)> _accessTokens = new();
    private WebServer _server = null!;

    /// <summary>The one of the shared server.</summary>
    public static IdentityServer Current { get; private set; } = null!;

    public Uri Address => _server.Address;

    /// <summary>While it is set, the service has a disturbance.</summary>
    public bool IsDown { get; set; }

    /// <summary>How many tokens were given for an address, for each kind of question.</summary>
    public ConcurrentQueue<(string Address, string Grant, string Scope)> Given { get; } = new();

    public async Task StartAsync() => (_server, Current) = (await WebServer.StartAsync(AnswerAsync), this);

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    /// <summary>What somebody does there: they sign in and agree.</summary>
    /// <returns>Where the browser goes then.</returns>
    public string Agree(string redirectUrl, string address)
    {
        var question = QueryHelpers.ParseQuery(new Uri(redirectUrl).Query);
        if (question["client_id"] != ClientId || question["response_type"] != "code" || question["code_challenge_method"] != "S256")
        {
            throw new InvalidOperationException($"The question is not in order: {redirectUrl}");
        }

        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _codes[code] = (address, question["code_challenge"]!, question["redirect_uri"]!, question["scope"]!);
        return $"{question["redirect_uri"]}?code={code}&state={question["state"]}";
    }

    public bool Takes(string address, string token) => _accessTokens.TryGetValue(token, out var known) && known.Address == address && known.Scope.Contains("outlook.office.com", StringComparison.Ordinal);

    /// <summary>Whose token it is, if it is good for this service.</summary>
    public string? FindOwner(string token, string service) => _accessTokens.TryGetValue(token, out var known) && known.Scope.Contains(service, StringComparison.Ordinal) ? known.Address : null;

    /// <summary>All access tokens end before their time, as after a change at the provider.</summary>
    public void EndAccessTokens(string address)
    {
        foreach (var (token, _) in _accessTokens.Where(entry => entry.Value.Address == address).ToArray())
        {
            _accessTokens.TryRemove(token, out _);
        }
    }

    /// <summary>The person has taken the consent back.</summary>
    public void TakeBack(string address)
    {
        foreach (var (token, _) in _refreshTokens.Where(entry => entry.Value == address).ToArray())
        {
            _refreshTokens.TryRemove(token, out _);
        }

        EndAccessTokens(address);
    }

    private async Task AnswerAsync(HttpContext http)
    {
        if (IsDown || http.Request.Path != "/token")
        {
            http.Response.StatusCode = IsDown ? 503 : 404;
            return;
        }

        var form = await http.Request.ReadFormAsync();
        var (address, scope) = ("", form["scope"].ToString());
        string? refusal = null;
        if (form["client_id"] != ClientId || form["client_secret"] != Secret)
        {
            refusal = "invalid_client";
        }
        else if (scope.Split(' ').Where(part => part.StartsWith("https://", StringComparison.Ordinal)).Select(part => new Uri(part).Host).Distinct().Count() != 1)
        {
            refusal = "invalid_scope";
        }
        else if (form["grant_type"] == "authorization_code")
        {
            refusal = _codes.TryRemove(form["code"]!, out var known) && known.Return == form["redirect_uri"]
                && known.Challenge == Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"]!))) ? null : "invalid_grant";
            address = known.Address;
        }
        else if (form["grant_type"] == "refresh_token")
        {
            refusal = _refreshTokens.TryRemove(form["refresh_token"]!, out address!) ? null : "invalid_grant";
        }

        if (refusal is not null)
        {
            http.Response.StatusCode = 400;
            await http.Response.WriteAsJsonAsync(new { error = refusal, error_codes = Codes });
            return;
        }

        var (access, refresh) = ($"access-{Guid.NewGuid():N}", $"refresh-{Guid.NewGuid():N}");
        _accessTokens[access] = (address, scope);
        _refreshTokens[refresh] = address;
        Given.Enqueue((address, form["grant_type"]!, scope));
        var claims = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(new { aud = ClientId, email = address, preferred_username = address, name = "Olive Outlook" }));
        await http.Response.WriteAsJsonAsync(new { token_type = "Bearer", access_token = access, refresh_token = refresh, expires_in = 3599, scope, id_token = $"e30.{claims}.c2ln" });
    }
}
