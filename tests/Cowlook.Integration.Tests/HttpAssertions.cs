using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Xunit;

namespace Cowlook.Integration.Tests;

internal static class HttpAssertions
{
    public static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    /// <summary>
    /// Sends a request again if the mail server was out of reach, as a client may do (architecture/05, section 3.9). Dovecot starts a
    /// process for every look at the filters, and starts none for a while when the clock of the machine steps back.
    /// </summary>
    public static async Task<HttpResponseMessage> SendPatientlyAsync(this HttpClient browser, Func<HttpRequestMessage> create)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = create();
            var response = await browser.SendAsync(request, TestContext.Current.CancellationToken);
            if (response.StatusCode != HttpStatusCode.ServiceUnavailable || attempt == 3)
            {
                return response;
            }

            response.Dispose();
            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Checks everything a client may rely on in an error, and that the endpoint declares it.</summary>
    public static async Task<Problem> AssertProblemAsync(this HttpResponseMessage response, int status, string code)
    {
        var token = TestContext.Current.CancellationToken;
        var body = await response.Content.ReadAsStringAsync(token);
        Assert.True(status == (int)response.StatusCode, $"Expected {status} {code}, got {(int)response.StatusCode} {body}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.Contains(ApiHeaders.Build));

        var problem = await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Problem, token);
        Assert.NotNull(problem);
        Assert.Equal((status, code, $"urn:cowlook:problem:{code}"), (problem.Status, problem.Code, problem.Type));
        Assert.Matches("^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$", problem.TraceId);
        Assert.Equal(ProblemCatalog.Entries[code].IsRetryable, problem.Retryable);
        Assert.Equal(response.Headers.RetryAfter?.Delta?.TotalSeconds, problem.RetryAfter);

        var request = response.RequestMessage!;
        var operation = ApiDocument.Current.Find(request.Method.Method, request.RequestUri!.AbsolutePath);
        Assert.True(operation?.Declares(status, code) ?? code == ProblemCodes.NotFound,
            $"{request.Method} {request.RequestUri.AbsolutePath} does not declare {status} {code}.");
        return problem;
    }

    public static IEnumerable<string> Pointers(this Problem problem) => problem.Errors!.Select(error => error.Pointer);
}
