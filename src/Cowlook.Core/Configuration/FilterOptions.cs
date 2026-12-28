namespace Cowlook.Core.Configuration;

/// <param name="Endpoint">ManageSieve.</param>
/// <param name="AllowedRedirectDomains">
/// Domains that rules and forwarding may send mail to besides those of the account itself, or null for every domain.
/// </param>
public sealed record FilterOptions(EndpointOptions Endpoint, IReadOnlyList<string>? AllowedRedirectDomains = null);
