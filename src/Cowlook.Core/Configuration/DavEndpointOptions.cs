namespace Cowlook.Core.Configuration;

/// <summary>The server for calendars, tasks and address books.</summary>
/// <param name="BaseUrl">Root of the DAV service.</param>
/// <param name="IsSogo">False for a server that follows the standards.</param>
/// <param name="MaxConcurrentRequests">For all users together. SOGo shares its few workers with every phone.</param>
public sealed record DavEndpointOptions(Uri BaseUrl, bool IsSogo, int MaxConcurrentRequests);
