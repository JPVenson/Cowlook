using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;

namespace Cowlook.Client.Core;

public sealed partial class MailApi(HttpClient http)
{
    private static readonly string Build = typeof(MailApi).Assembly.GetName().Version?.ToString() ?? "dev";

    public Task<BootstrapResponse> BootstrapAsync(CancellationToken cancellationToken) =>
        ReadAsync(HttpMethod.Get, Routes.Bootstrap, null, null, ApiJson.Default.BootstrapResponse, cancellationToken);

    public Task<DemoWindow> QueryAsync(Guid principal, DemoQuery query, CancellationToken cancellationToken) =>
        ReadAsync(HttpMethod.Post, Routes.DemoMessages, principal, JsonContent.Create(query, ApiJson.Default.DemoQuery),
            ApiJson.Default.DemoWindow, cancellationToken);

    public Task<SettingsDocument> SaveAsync(Guid principal, ViewSettingsPatch patch, CancellationToken cancellationToken) =>
        ReadAsync(HttpMethod.Patch, Routes.Settings, principal, JsonContent.Create(patch, ApiJson.Default.ViewSettingsPatch),
            ApiJson.Default.SettingsDocument, cancellationToken);

    public async Task SignOutAsync(Guid principal, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, Routes.SignOut, principal, null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private async Task<T> ReadAsync<T>(HttpMethod method, string route, Guid? principal, HttpContent? body,
        JsonTypeInfo<T> type, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, route, principal, body, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(type, cancellationToken) ?? throw new JsonException();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string route, Guid? principal,
        HttpContent? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, $"{Routes.ApiPrefix}/{route}") { Content = body };
        request.Headers.Add("Cowlook-Client", Build);
        if (principal is not null)
        {
            request.Headers.Add("Cowlook-Principal", principal.Value.ToString("D"));
        }
        return await http.SendAsync(request, cancellationToken);
    }
}
