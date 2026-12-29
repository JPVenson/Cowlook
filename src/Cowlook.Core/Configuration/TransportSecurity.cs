namespace Cowlook.Core.Configuration;

/// <summary>How a connection is protected.</summary>
public enum TransportSecurity
{
    /// <summary>Encrypted from the first byte.</summary>
    Tls,

    /// <summary>It begins readable and is encrypted before anything secret is said. A server that does not offer it is not used.</summary>
    StartTls,

    /// <summary>Only for the mail server of the development environment.</summary>
    None
}
