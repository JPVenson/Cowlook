using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cowlook.Core.Configuration;

namespace Cowlook.Providers.Mailcow.Api;

/// <summary>Turns the one-time code of a sign-in into the profile of the mailbox. The tokens are dropped at once.</summary>
internal sealed class MailcowOAuthClient(HttpClient http, BackEndOptions backEnd, HostingOptions hosting)
{
    private readonly SecretFileReader _secret = new(backEnd.Mailcow.ClientSecretFile);

    /// <returns>The profile, or null if mailcow does not accept the code.</returns>
    /// <exception cref="MailcowRefusedException">mailcow does not accept client id or secret.</exception>
    /// <exception cref="MailcowUnavailableException">mailcow did not answer.</exception>
    public async Task<MailcowProfile?> RedeemAsync(string code, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = $"{hosting.PublicUrl}auth/oauth/{backEnd.Id}/callback",
            ["client_id"] = backEnd.Mailcow.ClientId,
            ["client_secret"] = _secret.Read()
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, "oauth/token") { Content = content };
        var (status, answer) = await SendAsync(request, cancellationToken);
        if (status != HttpStatusCode.OK)
        {
            return (string?)answer["error"] switch
            {
                "invalid_grant" => null,
                "invalid_client" => throw new MailcowRefusedException("mailcow refused the OAuth2 client."),
                var error => throw new MailcowUnavailableException($"The token endpoint answered {(int)status} {error}.")
            };
        }

        using var profileRequest = new HttpRequestMessage(HttpMethod.Get, "oauth/profile");
        profileRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", (string?)answer["access_token"]);
        var (_, profile) = await SendAsync(profileRequest, cancellationToken);
        return new(
            (string?)profile["email"] is { Length: > 0 } email && (bool?)profile["success"] == true ? email.ToLowerInvariant() : null,
            (string?)profile["full_name"]);
    }

    private async Task<(HttpStatusCode Status, JsonObject Answer)> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonNode.ParseAsync(body, cancellationToken: cancellationToken) is JsonObject answer
                ? (response.StatusCode, answer)
                : throw new MailcowUnavailableException("The OAuth2 endpoint did not answer with an object.");
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new MailcowUnavailableException("mailcow's OAuth2 endpoint did not answer.", exception);
        }
    }
}
