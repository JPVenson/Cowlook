using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Core.Broker;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>The broker as the server uses it.</summary>
internal sealed class BrokerClient : IBroker, IDisposable
{
    private readonly HttpClient _http;

    public BrokerClient(Uri address, string token, HttpMessageHandler? handler = null)
    {
        _http = new(handler ?? new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(5) })
        {
            BaseAddress = address, Timeout = TimeSpan.FromSeconds(25)
        };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public Task<BrokerSignIn> SignInAsync(string code, IReadOnlyCollection<string> held, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, "v1/sign-ins", JsonContent.Create(new SignInRequest(code, [.. held]), BrokerJson.Default.SignInRequest),
            BrokerJson.Default.BrokerSignIn, cancellationToken);

    public Task<GrantSync> SyncAsync(IReadOnlyCollection<string> held, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, "v1/grants/sync", JsonContent.Create(new SyncRequest([.. held]), BrokerJson.Default.SyncRequest),
            BrokerJson.Default.GrantSync, cancellationToken);

    public Task<GrantCheck> CheckAsync(string grantId, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, $"v1/grants/{Uri.EscapeDataString(grantId)}/check", null, BrokerJson.Default.GrantCheck, cancellationToken);

    public Task<MailboxDetails> GetMailboxAsync(string grantId, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, $"v1/grants/{Uri.EscapeDataString(grantId)}/mailbox", null, BrokerJson.Default.MailboxDetails, cancellationToken);

    public async Task ReleaseAsync(string grantId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, $"v1/grants/{Uri.EscapeDataString(grantId)}/release", null, cancellationToken);
    }

    public void Dispose() => _http.Dispose();

    private async Task<T> SendAsync<T>(
        HttpMethod method, string route, HttpContent? body, JsonTypeInfo<T> type, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, route, body, cancellationToken);
        try
        {
            return await response.Content.ReadFromJsonAsync(type, cancellationToken)
                ?? throw new BrokerUnavailableException("The broker answered with nothing.");
        }
        catch (JsonException exception)
        {
            throw new BrokerUnavailableException("The broker's answer cannot be read.", exception);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string route, HttpContent? body, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            using var request = new HttpRequestMessage(method, route) { Content = body };
            response = await _http.SendAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new BrokerUnavailableException("The broker does not answer.", exception);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Forbidden
                && await response.Content.ReadFromJsonAsync(BrokerJson.Default.Refusal, cancellationToken) is { } refusal)
            {
                throw new SignInRefusedException(refusal.Reason);
            }

            throw new BrokerUnavailableException($"The broker answered {(int)response.StatusCode}.");
        }
    }
}
