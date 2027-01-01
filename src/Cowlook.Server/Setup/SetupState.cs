namespace Cowlook.Server.Setup;

/// <summary>What the files say, whoever has written them.</summary>
/// <param name="BackEndId">Part of the redirect address.</param>
/// <param name="HasClientId">Whether there is another one than that of the example.</param>
/// <param name="MailcowNetwork">The Docker network with mailcow's containers that cowlook joins, or null.</param>
/// <param name="ProxyNetwork">The Docker network where a reverse proxy finds cowlook, or null.</param>
/// <param name="IsWebElsewhere">mailcow's web server has a place of its own in the settings.</param>
internal sealed record SetupState(
    string Host, Uri WebUrl, string MailcowHost, string MailcowAddress, string Bind, string BrokerSubnet, string BackEndId, bool HasClientId, string? MailcowNetwork, string? ProxyNetwork, bool IsWebElsewhere)
{
    /// <summary>Other names under which people open cowlook. mailcow knows <see cref="Host"/> only.</summary>
    public IReadOnlyList<string> OtherHosts { get; init; } = [];

    public IEnumerable<string> Hosts => OtherHosts.Prepend(Host);

    public bool IsMailcowHere => MailcowAddress == SetupSettings.ThisHost;

    /// <summary>A proxy of the operator reaches a port of this host. mailcow's nginx is in a container and needs an address of the bridge.</summary>
    public bool HasOwnProxy => Bind.StartsWith("127.", StringComparison.Ordinal);

    /// <summary>What a reverse proxy sends requests to. One in a container finds cowlook by its name.</summary>
    public string Target => ProxyNetwork is null ? $"http://{Bind}:8480" : "http://cowlook:8080";

    public string RedirectAddress => $"https://{Host}/auth/oauth/{BackEndId}/callback";
}
