using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Cowlook.Server.Setup;

/// <summary>What a container can see of the host it runs on.</summary>
internal static class HostNetwork
{
    private const string Names = "/etc/hosts", Mark = "# cowlook setup", Mounts = "/proc/self/mountinfo";

    /// <summary>
    /// The host as its containers see it: the gateway of Docker's default bridge, unless somebody has named another network. A container in the
    /// network of the host sees the bridge itself, and its gateway would be the router.
    /// </summary>
    public static IPAddress? Gateway => Bridge ?? Interfaces.SelectMany(card => card.GatewayAddresses).Select(gateway => gateway.Address).FirstOrDefault(IsUsable);

    /// <summary>The address of this container.</summary>
    public static IPAddress? Own => Interfaces.Where(card => card.GatewayAddresses.Count != 0).SelectMany(card => card.UnicastAddresses).Select(own => own.Address).FirstOrDefault(IsUsable);

    private static IPAddress? Bridge => NetworkInterface.GetAllNetworkInterfaces().Where(card => card.Name == "docker0").SelectMany(card => card.GetIPProperties().UnicastAddresses)
        .Select(own => own.Address).FirstOrDefault(IsUsable);

    private static IEnumerable<IPInterfaceProperties> Interfaces => NetworkInterface.GetAllNetworkInterfaces()
        .Where(card => card.OperationalStatus == OperationalStatus.Up && card.NetworkInterfaceType != NetworkInterfaceType.Loopback).Select(card => card.GetIPProperties());

    /// <summary>
    /// Gives a name an address inside of this container, as <c>extra_hosts</c> does it for the others. So the check takes the way they will take.
    /// </summary>
    /// <returns>Whether that was possible.</returns>
    public static bool Map(string name, IPAddress address)
    {
        try
        {
            // The first line counts. Docker has bound the file into the container, so it can only be written in its place.
            var lines = File.ReadAllLines(Names).Where(line => !line.EndsWith(Mark, StringComparison.Ordinal));
            File.WriteAllText(Names, string.Join('\n', lines.Prepend($"{address}\t{name}\t{Mark}")) + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether something of the host is bound to a directory. What is written elsewhere in a container is gone with it.</summary>
    public static bool IsMounted(string directory) =>
        !File.Exists(Mounts) || File.ReadLines(Mounts).Any(line => line.Split(' ') is [_, _, _, _, var target, ..] && target == directory);

    private static bool IsUsable(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork && !address.Equals(IPAddress.Any);
}
