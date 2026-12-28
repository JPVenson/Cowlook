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

    /// <summary>For a request the browser sends by itself, because .NET should not hold the file.</summary>
    internal UploadTarget CreateUploadTarget(string route)
    {
        var headers = new Dictionary<string, string> { [ApiHeaders.Client] = BuildId };
        if (session.PrincipalId is { } principalId)
        {
            headers[ApiHeaders.Principal] = principalId.ToString("D");
        }

        return new($"/{Routes.ApiPrefix}/{route}", headers);
    }

    /// <summary>For requests whose answer says nothing but that it worked.</summary>
    internal async Task SendAsync(HttpMethod method, string route, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, route, body: null, HttpCompletionOption.ResponseContentRead, cancellationToken);
    }

    /// <summary>A deletion that is refused if the thing has another version by now.</summary>
    internal async Task SendAsync(HttpMethod method, string route, string? ifMatch, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, route, body: null, HttpCompletionOption.ResponseContentRead, cancellationToken, ifMatch);
    }

    /// <summary>For requests with a body whose answer says nothing but that it worked.</summary>
    internal async Task PostAsync<TRequest>(string route, TRequest body, JsonTypeInfo<TRequest> requestType, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, route, JsonContent.Create(body, requestType), HttpCompletionOption.ResponseContentRead, cancellationToken);
    }

    /// <summary>Opens an answer that goes on for as long as somebody reads it.</summary>
    internal Task<HttpResponseMessage> OpenAsync(string route, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, route, body: null, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

    internal async Task<TResponse> SendAsync<TResponse>(HttpMethod method, string route, HttpContent? body,
        JsonTypeInfo<TResponse> responseType, CancellationToken cancellationToken, string? ifMatch = null)
    {
        using var response = await SendAsync(method, route, body, HttpCompletionOption.ResponseContentRead, cancellationToken, ifMatch);
        return await response.Content.ReadFromJsonAsync(responseType, cancellationToken)
            ?? throw new JsonException("The server answered with an empty document.");
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string route, HttpContent? body, HttpCompletionOption completion, CancellationToken cancellationToken,
        string? ifMatch = null)
    {
        using var request = new HttpRequestMessage(method, $"{Routes.ApiPrefix}/{route}") { Content = body };
        request.Headers.Add(ApiHeaders.Client, BuildId);
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        if (session.PrincipalId is { } principalId)
        {
            request.Headers.Add(ApiHeaders.Principal, principalId.ToString("D"));
        }

        var response = await http.SendAsync(request, completion, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            throw new ApiException(response.StatusCode, await ReadProblemAsync(response, cancellationToken));
        }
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
