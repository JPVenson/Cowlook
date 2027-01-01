namespace Cowlook.Server.Setup;

/// <summary>What the operator has answered. It ends up in <c>.env</c> and <c>config/cowlook.json</c>.</summary>
/// <param name="MailcowName">What people see for the mail server.</param>
/// <param name="MailcowAddress">Where mailcow is: an address, or <see cref="ThisHost"/>.</param>
/// <param name="Bind">The address of the host where the reverse proxy reaches cowlook.</param>
/// <param name="Subnet">Network between the proxy and cowlook. Its gateway is a trusted proxy.</param>
/// <param name="BrokerSubnet">Network from which mailcow's API is called.</param>
/// <param name="Image">With the tag the operator follows.</param>
internal sealed record SetupSettings(
    string Host, string MailcowHost, string MailcowName, string MailcowAddress, string Bind, string Subnet, string BrokerSubnet, string Image, bool LooksForVersions, bool ShowsQuarantine,
    bool OffersTemporaryAddresses, bool OffersSpamFilter)
{
    public const string ThisHost = "host-gateway";

    /// <summary>Other names under which people open cowlook.</summary>
    public IReadOnlyList<string> OtherHosts { get; init; } = [];

    /// <summary>Where browsers find mailcow's pages.</summary>
    public required Uri WebUrl { get; init; }

    /// <summary>The services that are not where the name of mailcow leads, with their usual port.</summary>
    public required IReadOnlyDictionary<MailcowService, ServicePlace> Places { get; init; }

    /// <summary>A Docker network with mailcow's containers, or null.</summary>
    public string? MailcowNetwork { get; init; }

    /// <summary>A Docker network with the reverse proxy in it, or null if that is no container.</summary>
    public string? ProxyNetwork { get; init; }

    /// <summary>Who else may say for whom a request is, beside the gateway of <see cref="Subnet"/>.</summary>
    public IReadOnlyList<string> TrustedProxies { get; init; } = [];
}
