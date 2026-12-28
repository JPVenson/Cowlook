using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Rules;

/// <summary>Where and as whom the filter of an account is managed.</summary>
/// <param name="Endpoint">The certificate must carry this host name.</param>
/// <param name="GetCredentialAsync">Asked at every connect. May throw what the caller wants to see; it is passed on.</param>
public sealed record FilterAccount(
    AccountId AccountId,
    EndpointOptions Endpoint,
    Func<CancellationToken, ValueTask<FilterCredential>> GetCredentialAsync)
{
    /// <summary>Additional root certificates (PEM), or null.</summary>
    public string? TrustAnchorFile { get; init; }

    public FilterTransportSecurity Security { get; init; } = FilterTransportSecurity.StartTls;
}
