namespace Cowlook.Core.Configuration;

public sealed record EndpointOptions(string Host, int Port)
{
    public TransportSecurity Security { get; init; } = TransportSecurity.Tls;

    /// <summary>The name the certificate must carry if it is not that of the back end.</summary>
    public string? ServerName { get; init; }
}
