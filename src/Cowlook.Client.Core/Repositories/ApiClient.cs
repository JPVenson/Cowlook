using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

/// <summary>Sends typed requests to the unified API with the headers its request filter demands.</summary>
public sealed class ApiClient(HttpClient http, ClientSession session)
{
    private static readonly string BuildId = typeof(ApiClient).Assembly.GetName().Version?.ToString() ?? "dev";

    internal Task<TResponse> GetAsync<TResponse>(
        string route, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, route, body: null, responseType, cancellationToken);

    internal Task<TResponse> SendAsync<TRequest, TResponse>(HttpMethod method, string route, TRequest body,
        JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken) =>
        SendAsync(method, route, JsonContent.Create(body, requestType), responseType, cancellationToken);

    internal async Task<TResponse> SendAsync<TResponse>(HttpMethod method, string route, HttpContent? body,
        JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, $"{Routes.ApiPrefix}/{route}") { Content = body };
        request.Headers.Add(ApiHeaders.Client, BuildId);
        if (session.PrincipalId is { } principalId)
        {
            request.Headers.Add(ApiHeaders.Principal, principalId.ToString("D"));
        }

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new ApiException(response.StatusCode, await ReadProblemAsync(response, cancellationToken));
        }

        return await response.Content.ReadFromJsonAsync(responseType, cancellationToken)
            ?? throw new JsonException("The server answered with an empty document.");
    }

    private static async Task<Problem?> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json")
        {
            return null;
        }

        try
        {
            return await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Problem, cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
