namespace Cowlook.Core.Configuration;

/// <param name="MaxConnections">For all users together.</param>
public sealed record ImapOptions(EndpointOptions Endpoint, int MaxConnections);
