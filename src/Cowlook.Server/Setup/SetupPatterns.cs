using System.Text.RegularExpressions;

namespace Cowlook.Server.Setup;

/// <summary>What fits as an answer. The answers go into files that other programs read, so nothing else may pass.</summary>
internal static partial class SetupPatterns
{
    [GeneratedRegex(@"^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z0-9]([a-z0-9-]*[a-z0-9])?\z", RegexOptions.NonBacktracking)]
    public static partial Regex HostName();

    /// <summary>One or more, with commas or blanks between them.</summary>
    [GeneratedRegex(@"^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z0-9]([a-z0-9-]*[a-z0-9])?([, ]+([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z0-9]([a-z0-9-]*[a-z0-9])?)*\z", RegexOptions.NonBacktracking)]
    public static partial Regex HostNames();

    /// <summary>An address, or the word of Docker for this host.</summary>
    [GeneratedRegex(@"^(host-gateway|[0-9]{1,3}(\.[0-9]{1,3}){3}|[0-9a-fA-F]*:[0-9a-fA-F:.]+)\z")]
    public static partial Regex Address();

    [GeneratedRegex(@"^\P{C}{1,64}\z")]
    public static partial Regex Name();

    [GeneratedRegex(@"^(own|mailcow|container)\z")]
    public static partial Regex Proxy();

    /// <summary>The same where mailcow is not on this host, so that its nginx cannot be the proxy.</summary>
    [GeneratedRegex(@"^(own|container)\z")]
    public static partial Regex ProxyWithoutMailcow();

    /// <summary>A name in DNS or of a container, or an address, with or without a port.</summary>
    [GeneratedRegex(@"^[a-zA-Z0-9]([a-zA-Z0-9._-]{0,251}[a-zA-Z0-9])?(:([1-9][0-9]{0,3}|[1-5][0-9]{4}|6[0-4][0-9]{3}|65[0-4][0-9]{2}|655[0-2][0-9]|6553[0-5]))?\z")]
    public static partial Regex Service();

    /// <summary>As browsers get it: the root of a site.</summary>
    [GeneratedRegex(@"^https://([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z0-9]([a-z0-9-]*[a-z0-9])?(:[1-9][0-9]{0,4})?/?\z", RegexOptions.NonBacktracking)]
    public static partial Regex WebAddress();

    /// <summary>What Docker allows. "none" is no network here.</summary>
    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,127}\z")]
    public static partial Regex DockerNetwork();

    [GeneratedRegex(@"^([0-9]{1,3}(\.[0-9]{1,3}){3}/[0-9]{1,2}|[0-9a-fA-F:]+/[0-9]{1,3})\z")]
    public static partial Regex Subnet();

    [GeneratedRegex(@"^(y|yes|n|no)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex YesOrNo();

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,100}\z")]
    public static partial Regex ClientId();

    /// <summary>As in a Compose file, with or without a tag.</summary>
    [GeneratedRegex(@"^[a-z0-9]([a-zA-Z0-9._:/@-]*[a-zA-Z0-9])?\z")]
    public static partial Regex Image();

    /// <summary>The third number tells the networks apart, and the gateway is the first address.</summary>
    [GeneratedRegex(@"^[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}\.0/24\z")]
    public static partial Regex Network();
}
