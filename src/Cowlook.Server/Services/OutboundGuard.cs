using System.Net;
using System.Net.Sockets;

namespace Cowlook.Server.Services;

/// <summary>
/// Decides where this server may connect to when somebody else has chosen the address (D-47): to the public Internet and not to what
/// is around the server. The address is checked after the name was resolved, and the connection goes to exactly that address.
/// </summary>
/// <param name="deniedHosts">cowlook's own servers, which have clients of their own.</param>
/// <param name="deniedNetworks">Further networks the operator has named.</param>
/// <param name="isAllowed">For tests: which addresses may be reached instead of the public ones.</param>
/// <param name="allowedNetworks">What the operator allows besides that, also if one of cowlook's own servers is there.</param>
internal sealed class OutboundGuard(
    IEnumerable<string> deniedHosts, IReadOnlyList<IPNetwork> deniedNetworks, Func<IPAddress, bool>? isAllowed = null, IReadOnlyList<IPNetwork>? allowedNetworks = null)
{
    private static readonly IPNetwork[] Reserved =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24",
            "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3",
            "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20"
        }.Select(IPNetwork.Parse)
    ];

    private readonly HashSet<string> _deniedHosts = new(deniedHosts, StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the address names one of the denied hosts. With a dot at the end it is the same host.</summary>
    public bool IsDenied(Uri address) => IsDenied(address.IdnHost);

    /// <summary>The same, unless the operator allows the network this host is in.</summary>
    public async Task<bool> IsDeniedAsync(Uri address, CancellationToken cancellationToken)
    {
        try
        {
            return IsDenied(address) && !(await Dns.GetHostAddressesAsync(address.IdnHost, cancellationToken)).All(IsNamed);
        }
        catch (SocketException)
        {
            return true;
        }
    }

    /// <summary>Opens a connection for <see cref="SocketsHttpHandler.ConnectCallback"/>.</summary>
    /// <exception cref="HttpRequestException">One of the addresses of the host is not allowed.</exception>
    public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        if (addresses.Length == 0 || !addresses.All(IsAllowed) || (IsDenied(context.DnsEndPoint.Host) && !addresses.All(IsNamed)))
        {
            throw new HttpRequestException(HttpRequestError.ConnectionError, "This address is not on the public Internet.");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Everything that is not reserved for private networks, the machine itself, groups or documentation.</summary>
    internal static bool IsPublic(IPAddress address)
    {
        address = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return !Reserved.Any(network => network.BaseAddress.AddressFamily == address.AddressFamily && network.Contains(address))
            && (address.AddressFamily == AddressFamily.InterNetwork || IPNetwork.Parse("2000::/3").Contains(address));
    }

    private bool IsDenied(string host) => _deniedHosts.Contains(host.TrimEnd('.'));

    private bool IsAllowed(IPAddress address) => IsNamed(address) || ((isAllowed ?? IsPublic)(address) && !deniedNetworks.Any(network => network.Contains(address)));

    private bool IsNamed(IPAddress address)
    {
        address = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return allowedNetworks?.Any(network => network.Contains(address)) == true;
    }
}
