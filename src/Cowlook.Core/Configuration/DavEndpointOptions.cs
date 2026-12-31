namespace Cowlook.Core.Configuration;

/// <summary>The server for calendars, tasks and address books.</summary>
/// <param name="BaseUrl">Root of the DAV service.</param>
/// <param name="IsSogo">False for a server that follows the standards.</param>
/// <param name="MaxConcurrentRequests">For all users together. SOGo shares its few workers with every phone.</param>
public sealed record DavEndpointOptions(Uri BaseUrl, bool IsSogo, int MaxConcurrentRequests)
{
    /// <summary>Where the server for <see cref="BaseUrl"/> is as seen from here, if that is not where the address leads.</summary>
    public EndpointOptions? Endpoint { get; init; }
}
