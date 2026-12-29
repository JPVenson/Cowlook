using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Graph;

/// <summary>The authorisation code flow of the Microsoft identity platform (architecture/13, 4 and 5).</summary>
/// <param name="readSecret">Reads the file every time, so that a new secret counts at once.</param>
internal sealed partial class OAuthClient(
    IReadOnlyDictionary<string, OAuthOptions> servers, HostingOptions hosting, HttpClient http, Func<SecretFile, string?> readSecret, TimeProvider clock, ILogger<OAuthClient> logger) : IOAuthClient
{
    private const string Identity = "openid email profile offline_access";

    /// <summary>The provider names a time that began when it answered.</summary>
    private static readonly TimeSpan Reserve = TimeSpan.FromMinutes(1);

    public Uri CreateAddress(string backEndId, string state, string challenge, string? address)
    {
        var options = servers[backEndId];
        var query = new Dictionary<string, string?>
        {
            ["client_id"] = options.ClientId, ["response_type"] = "code", ["redirect_uri"] = ReturnAddress(backEndId), ["response_mode"] = "query",

            // One question for everything. A token is good for one of the services only, but the consent counts for both.
            ["scope"] = string.Join(' ', new[] { Identity, options.MailScope, options.CalendarScope }.OfType<string>()),
            ["state"] = state, ["code_challenge"] = challenge, ["code_challenge_method"] = "S256", ["prompt"] = "select_account", ["login_hint"] = address
        };
        return new(options.Authority, "authorize?" + string.Join('&', query.Where(pair => pair.Value is not null).Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value!)}")));
    }

    public async Task<OAuthGrant> RedeemAsync(string backEndId, string code, string verifier, CancellationToken cancellationToken)
    {
        var (grant, answer) = await AskAsync(backEndId, CredentialUse.Mail, new() { ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = ReturnAddress(backEndId), ["code_verifier"] = verifier }, cancellationToken);
        if (grant.RefreshToken is null)
        {
            throw new CredentialRefusedException("The provider gives no lasting access.");
        }

        // It comes from the provider over TLS, so its signature proves nothing more.
        var claims = ReadClaims((string?)answer["id_token"]);
        return (string?)claims?["aud"] == servers[backEndId].ClientId && ((string?)claims["email"] ?? (string?)claims["preferred_username"]) is { Length: > 0 } address
            ? grant with { Address = address, Name = (string?)claims["name"] }
            : throw new CredentialRefusedException("The provider does not say whose mailbox it is.");
    }

    public async Task<OAuthGrant> RefreshAsync(string backEndId, string refreshToken, CredentialUse use, CancellationToken cancellationToken) =>
        (await AskAsync(backEndId, use, new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken }, cancellationToken)).Grant;

    private string ReturnAddress(string backEndId) => $"{hosting.PublicUrl}auth/link/{backEndId}/callback";

    private async Task<(OAuthGrant Grant, JsonObject Answer)> AskAsync(string backEndId, CredentialUse use, Dictionary<string, string> question, CancellationToken cancellationToken)
    {
        var options = servers[backEndId];
        var scope = use == CredentialUse.Mail ? $"{Identity} {options.MailScope}" : options.CalendarScope ?? throw new CredentialRefusedException("Nobody has asked for the calendars.");
        question["client_id"] = options.ClientId;
        question["scope"] = scope;
        question["client_secret"] = readSecret(options.ClientSecretFile) ?? throw new BackEndUnavailableException($"The file of {options.ClientSecretFile.Key} can no longer be read.");
        var now = clock.GetUtcNow();
        var (status, answer) = await SendAsync(new(options.Authority, "token"), question, cancellationToken);
        if (status == HttpStatusCode.OK && (string?)answer["access_token"] is { Length: > 0 } token)
        {
            var seconds = answer["expires_in"] is JsonValue value && double.TryParse(value.ToString(), System.Globalization.CultureInfo.InvariantCulture, out var given) ? given : 0;
            return (new(token, now + TimeSpan.FromSeconds(seconds) - Reserve, (string?)answer["refresh_token"]), answer);
        }

        var error = (string?)answer["error"] ?? "";
        LogRefusal(backEndId, (int)status, error, string.Join(',', answer["error_codes"] as JsonArray ?? []));
        throw error is "invalid_grant" or "interaction_required" or "consent_required" or "login_required" or "access_denied"
            ? new CredentialRefusedException($"The provider wants the person to sign in again: {error}.")
            : new BackEndUnavailableException($"The sign-in service answered {(int)status} {error}.");
    }

    private async Task<(HttpStatusCode Status, JsonObject Answer)> SendAsync(Uri address, Dictionary<string, string> question, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new FormUrlEncodedContent(question);
            using var response = await http.PostAsync(address, content, cancellationToken);
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonNode.ParseAsync(body, cancellationToken: cancellationToken) is JsonObject answer
                ? (response.StatusCode, answer) : throw new BackEndUnavailableException("The sign-in service did not answer with an object.");
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new BackEndUnavailableException($"{address.Host} did not answer.", exception);
        }
    }

    private static JsonObject? ReadClaims(string? token)
    {
        if (token?.Split('.') is not [_, var body, _])
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(Encoding.UTF8.GetString(System.Buffers.Text.Base64Url.DecodeFromChars(body))) as JsonObject;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return null;
        }
    }

    [LoggerMessage(960, LogLevel.Warning, "The sign-in service of {BackEnd} answered {Status} {Error} ({Codes}).", EventName = "OAuthRefused")]
    private partial void LogRefusal(string backEnd, int status, string error, string codes);
}
