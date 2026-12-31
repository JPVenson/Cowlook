using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Rules;

/// <summary>Where and as whom the filter of an account is managed.</summary>
/// <param name="Endpoint">The certificate must carry its host or its server name.</param>
/// <param name="GetCredentialAsync">Asked at every connect. May throw what the caller wants to see; it is passed on.</param>
public sealed record FilterAccount(
    AccountId AccountId,
    EndpointOptions Endpoint,
    Func<CancellationToken, ValueTask<FilterCredential>> GetCredentialAsync)
{
    /// <summary>Additional root certificates (PEM), or null.</summary>
    public string? TrustAnchorFile { get; init; }

    public FilterTransportSecurity Security { get; init; } = FilterTransportSecurity.StartTls;

    /// <summary>An account of a server from the settings. Without a word about it, the certificate is the one for the name of the server, wherever its filters are.</summary>
    /// <param name="endpoint">Where the server has its filters.</param>
    public static FilterAccount Create(AccountId id, BackEndOptions server, EndpointOptions endpoint, Func<CancellationToken, ValueTask<FilterCredential>> getCredentialAsync) =>
        new(id, endpoint with { ServerName = endpoint.ServerName ?? server.Hostname }, getCredentialAsync)
        {
            TrustAnchorFile = server.TrustAnchorFile,
            Security = endpoint.Security == TransportSecurity.None ? FilterTransportSecurity.NoneForDevelopment : FilterTransportSecurity.StartTls
        };
}
