using System.Globalization;

namespace Cowlook.Server.Setup;

/// <summary>Where cowlook reaches a service.</summary>
/// <param name="Host">A name in DNS, the name of a container in a network cowlook joins, or an address.</param>
/// <param name="ServerName">The name its certificate carries, if it is not the one that is expected there.</param>
internal sealed record ServicePlace(string Host, int Port, string? ServerName = null)
{
    /// <param name="text">A host, with or without a port. <see cref="SetupPatterns.Service"/> has looked at it.</param>
    public static ServicePlace Parse(string text, int usualPort)
    {
        var colon = text.LastIndexOf(':');
        return colon < 0 ? new(text, usualPort) : new(text[..colon], int.Parse(text[(colon + 1)..], CultureInfo.InvariantCulture));
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Host}:{Port}");
}
