using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Providers;

namespace Cowlook.Providers.Graph;

/// <summary>
/// The requests of one account at Microsoft Graph (architecture/13, 7.5 to 7.7). One write and one synchronisation run at the same time at
/// most, and the service allows four requests at once.
/// </summary>
internal sealed class GraphClient(HttpClient http, Uri root, GroupwareAccount account, ITraceWriter? trace = null)
{
    public async Task<JsonObject> GetAsync(string path, CancellationToken cancellationToken)
    {
        var (status, answer) = await SendAsync(HttpMethod.Get, path, null, cancellationToken);
        return status == HttpStatusCode.OK && answer is not null ? answer : throw Explain(status, answer, null);
    }

    /// <summary>All pages of a list. Whoever is asked for the next one has to be the same service.</summary>
    public async IAsyncEnumerable<JsonObject> ListAsync(string path, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var next = path; next is not null;)
        {
            var page = await GetAsync(next, cancellationToken);
            foreach (var item in (page["value"] as JsonArray ?? []).OfType<JsonObject>())
            {
                yield return item;
            }

            next = (string?)page["@odata.nextLink"];
            if (next is not null && !next.StartsWith(root.AbsoluteUri, StringComparison.Ordinal))
            {
                throw new ProviderException(ProviderErrorKind.ProtocolViolation, "The next page is somewhere else.");
            }
        }
    }

    /// <returns>The answer whatever its status is, except for what has nothing to do with the request itself.</returns>
    /// <exception cref="ProviderException">No answer, no access, or too many requests.</exception>
    public async Task<(HttpStatusCode Status, JsonObject? Answer)> SendAsync(HttpMethod method, string path, JsonObject? body, CancellationToken cancellationToken)
    {
        for (var isRetry = false; ; isRetry = true)
        {
            var credential = await account.Credentials.GetAsync(cancellationToken);
            try
            {
                var (status, answer, pause) = await SendAsync(method, path, body, credential, cancellationToken);
                if (status == HttpStatusCode.Unauthorized)
                {
                    // A token can end before its time. The next one shows whether that was the reason.
                    await account.Credentials.ReportRejectedAsync(credential, CancellationToken.None);
                    if (!isRetry)
                    {
                        continue;
                    }
                }

                return status is HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError ? throw Explain(status, answer, pause) : (status, answer);
            }
            catch (ProviderException exception) when (exception.Kind == ProviderErrorKind.ConnectionLost && method == HttpMethod.Get && !isRetry)
            {
                // Nothing has changed over there.
            }
        }
    }

    public static ProviderException Explain(HttpStatusCode status, JsonObject? answer, TimeSpan? pause)
    {
        // The code is a word of the service. Its sentence can quote the entry, so it stays out.
        var code = (string?)(answer?["error"] as JsonObject)?["code"] ?? "";
        return new(status switch
        {
            HttpStatusCode.Unauthorized => ProviderErrorKind.AuthenticationFailed,
            HttpStatusCode.Forbidden => ProviderErrorKind.PermissionDenied,
            HttpStatusCode.NotFound or HttpStatusCode.Gone => ProviderErrorKind.NotFound,
            HttpStatusCode.Conflict => ProviderErrorKind.AlreadyExists,
            HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable => ProviderErrorKind.Throttled,
            >= HttpStatusCode.InternalServerError => ProviderErrorKind.Transient,
            >= HttpStatusCode.BadRequest => ProviderErrorKind.Rejected,
            _ => ProviderErrorKind.ProtocolViolation
        }, $"HTTP {(int)status} {code}".TrimEnd(), pause);
    }

    private async Task<(HttpStatusCode Status, JsonObject? Answer, TimeSpan? Pause)> SendAsync(HttpMethod method, string path, JsonObject? body, GroupwareCredential credential, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(root, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential.Password);

        // Keys that stay when an event moves, and descriptions as text. Without a zone the service answers in UTC.
        request.Headers.TryAddWithoutValidation("Prefer", "IdType=\"ImmutableId\"");
        request.Headers.TryAddWithoutValidation("Prefer", "outlook.body-content-type=\"text\"");
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        // Without the query, which can hold a filter, and without what is sent.
        trace?.WriteClient($"{method} {request.RequestUri!.AbsolutePath}{(body is null ? "" : $" {string.Join(',', body.Select(member => member.Key))}")}");
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            var answer = text.Length == 0 ? null : JsonNode.Parse(text) as JsonObject;
            trace?.WriteServer($"{(int)response.StatusCode} {(string?)(answer?["error"] as JsonObject)?["code"]}, {text.Length} characters, request {(response.Headers.TryGetValues("request-id", out var ids) ? ids.First() : "without an id")}");
            return (response.StatusCode, answer, response.Headers.RetryAfter?.Delta);
        }
        catch (JsonException exception)
        {
            throw new ProviderException(ProviderErrorKind.ProtocolViolation, "The service did not answer with JSON.", innerException: exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProviderException(ProviderErrorKind.Timeout, "The service did not answer in time.", innerException: exception);
        }
        catch (HttpRequestException exception)
        {
            throw new ProviderException(exception.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError ? ProviderErrorKind.Unreachable
                : exception.HttpRequestError == HttpRequestError.SecureConnectionError ? ProviderErrorKind.TlsFailure : ProviderErrorKind.ConnectionLost, exception.Message, innerException: exception);
        }
    }
}
