using System.Net;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

/// <summary>The server refused a request.</summary>
/// <param name="status">The HTTP status.</param>
/// <param name="problem">What the server said, or null if something in between answered, for example a proxy.</param>
public sealed class ApiException(HttpStatusCode status, Problem? problem)
    : HttpRequestException($"{(int)status} {problem?.Code ?? "without a problem document"}", inner: null, status)
{
    public Problem? Problem { get; } = problem;
}
