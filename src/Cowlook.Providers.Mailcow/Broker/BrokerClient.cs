using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;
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

    public async Task<IReadOnlyList<QuarantinedMessage>> ListQuarantineAsync(string grantId, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Get, QuarantineOf(grantId), cancellationToken);
        return response is null ? [] : await ReadAsync(response, BrokerJson.Default.IReadOnlyListQuarantinedMessage, cancellationToken);
    }

    public async Task<QuarantinedContent?> ReadQuarantinedAsync(string grantId, int id, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Get, $"{QuarantineOf(grantId)}/{id}", cancellationToken);
        return response is null ? null : await ReadAsync(response, BrokerJson.Default.QuarantinedContent, cancellationToken);
    }

    public async Task<bool> ReleaseQuarantinedAsync(string grantId, int id, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Post, $"{QuarantineOf(grantId)}/{id}/release", cancellationToken);
        return response is not null;
    }

    public async Task<bool> DeleteQuarantinedAsync(string grantId, int id, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Delete, $"{QuarantineOf(grantId)}/{id}", cancellationToken);
        return response is not null;
    }

    public async Task<IReadOnlyList<TemporaryAddress>> ListTemporaryAddressesAsync(string grantId, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Get, TemporaryAddressesOf(grantId), cancellationToken);
        return response is null ? [] : await ReadAsync(response, BrokerJson.Default.IReadOnlyListTemporaryAddress, cancellationToken);
    }

    public async Task<IReadOnlyList<TemporaryAddress>?> AddTemporaryAddressAsync(string grantId, TemporaryAddressTerm term, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Post, TemporaryAddressesOf(grantId), cancellationToken, JsonContent.Create(term, BrokerJson.Default.TemporaryAddressTerm));
        return response is null ? null : await ReadAsync(response, BrokerJson.Default.IReadOnlyListTemporaryAddress, cancellationToken);
    }

    public async Task<bool> ChangeTemporaryAddressAsync(string grantId, string address, TemporaryAddressTerm term, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Put, $"{TemporaryAddressesOf(grantId)}/{Uri.EscapeDataString(address)}", cancellationToken, JsonContent.Create(term, BrokerJson.Default.TemporaryAddressTerm));
        return response is not null;
    }

    public async Task<bool> DeleteTemporaryAddressAsync(string grantId, string address, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Delete, $"{TemporaryAddressesOf(grantId)}/{Uri.EscapeDataString(address)}", cancellationToken);
        return response is not null;
    }

    public async Task<IReadOnlyList<BookableRoom>> ListRoomsAsync(string grantId, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Get, $"v1/grants/{Uri.EscapeDataString(grantId)}/rooms", cancellationToken);
        return response is null ? [] : await ReadAsync(response, BrokerJson.Default.IReadOnlyListBookableRoom, cancellationToken);
    }

    public async Task<MailFetchList> ListFetchesAsync(string grantId, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Get, FetchesOf(grantId), cancellationToken);
        return response is null ? new([], []) : await ReadAsync(response, BrokerJson.Default.MailFetchList, cancellationToken);
    }

    public async Task<bool> AddFetchAsync(string grantId, MailFetchRequest request, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Post, FetchesOf(grantId), cancellationToken, JsonContent.Create(request, BrokerJson.Default.MailFetchRequest));
        return response is not null;
    }

    public async Task<bool> ChangeFetchAsync(string grantId, int id, MailFetchPatch patch, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Post, $"{FetchesOf(grantId)}/{id}", cancellationToken, JsonContent.Create(patch, BrokerJson.Default.MailFetchPatch));
        return response is not null;
    }

    public async Task<bool> DeleteFetchAsync(string grantId, int id, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Delete, $"{FetchesOf(grantId)}/{id}", cancellationToken);
        return response is not null;
    }

    public async Task<MailProtection?> FindProtectionAsync(string grantId, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Get, ProtectionOf(grantId), cancellationToken);
        return response is null ? null : await ReadAsync(response, BrokerJson.Default.MailProtection, cancellationToken);
    }

    public async Task<bool> ChangeProtectionAsync(string grantId, MailProtectionPatch patch, CancellationToken cancellationToken)
    {
        using var response = await TrySendAsync(HttpMethod.Post, ProtectionOf(grantId), cancellationToken, JsonContent.Create(patch, BrokerJson.Default.MailProtectionPatch));
        return response is not null;
    }

    public async Task ReleaseAsync(string grantId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, $"v1/grants/{Uri.EscapeDataString(grantId)}/release", null, cancellationToken);
    }

    public void Dispose() => _http.Dispose();

    private async Task<T> SendAsync<T>(
        HttpMethod method, string route, HttpContent? body, JsonTypeInfo<T> type, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, route, body, cancellationToken);
        return await ReadAsync(response, type, cancellationToken);
    }

    private static string FetchesOf(string grantId) => $"v1/grants/{Uri.EscapeDataString(grantId)}/mail-fetches";

    private static string ProtectionOf(string grantId) => $"v1/grants/{Uri.EscapeDataString(grantId)}/protection";

    private static string TemporaryAddressesOf(string grantId) => $"v1/grants/{Uri.EscapeDataString(grantId)}/temporary-addresses";

    private static string QuarantineOf(string grantId) => $"v1/grants/{Uri.EscapeDataString(grantId)}/quarantine";

    /// <returns>Null if there is no such thing.</returns>
    private async Task<HttpResponseMessage?> TrySendAsync(HttpMethod method, string route, CancellationToken cancellationToken, HttpContent? body = null)
    {
        try
        {
            return await SendAsync(method, route, body, cancellationToken);
        }
        catch (BrokerUnavailableException exception) when (exception.IsMissing)
        {
            return null;
        }
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> type, CancellationToken cancellationToken)
    {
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

            throw new BrokerUnavailableException($"The broker answered {(int)response.StatusCode}.") { IsMissing = response.StatusCode == HttpStatusCode.NotFound };
        }
    }
}
