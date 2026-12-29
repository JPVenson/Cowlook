using System.Text.RegularExpressions;

namespace Cowlook.Server.Setup;

/// <summary>What fits as an answer. The answers go into files that other programs read, so nothing else may pass.</summary>
internal static partial class SetupPatterns
{
    [GeneratedRegex(@"^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z0-9]([a-z0-9-]*[a-z0-9])?\z", RegexOptions.NonBacktracking)]
    public static partial Regex HostName();

    /// <summary>An address, or the word of Docker for this host.</summary>
    [GeneratedRegex(@"^(host-gateway|[0-9]{1,3}(\.[0-9]{1,3}){3}|[0-9a-fA-F]*:[0-9a-fA-F:.]+)\z")]
    public static partial Regex Address();

    [GeneratedRegex(@"^\P{C}{1,64}\z")]
    public static partial Regex Name();

    [GeneratedRegex(@"^(own|mailcow)\z")]
    public static partial Regex Proxy();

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
