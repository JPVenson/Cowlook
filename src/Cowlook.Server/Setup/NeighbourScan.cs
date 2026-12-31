using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Cowlook.Server.Setup;

/// <summary>
/// Finds the containers in the networks this container was started in, without asking Docker: it knocks at the addresses beside its own, and the
/// name service Docker has in such networks knows whose they are.
/// </summary>
internal static class NeighbourScan
{
    /// <summary>Docker gives out addresses from the beginning, so the first ones of a large network are enough.</summary>
    private const int MostAddresses = 1022;

    /// <summary>Whoever is there answers at once, also to say no.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1.5);

    private static readonly IPEndPoint NameService = new(IPAddress.Parse("127.0.0.11"), 53);

    /// <summary>Docker's default bridge has no names, so it is not among them.</summary>
    public static async Task<IReadOnlyList<DockerNetwork>> ListNetworksAsync()
    {
        var found = new List<DockerNetwork>();
        foreach (var card in NetworkInterface.GetAllNetworkInterfaces().Where(card => card.OperationalStatus == OperationalStatus.Up && card.NetworkInterfaceType != NetworkInterfaceType.Loopback).Select(card => card.GetIPProperties()))
        {
            foreach (var own in card.UnicastAddresses.Where(own => own.Address.AddressFamily == AddressFamily.InterNetwork))
            {
                // "<this container>.<its network>". A name Docker has made up has no dot.
                if (await FindNameAsync(own.Address) is { } name && name.Split('.', 2) is [_, var network])
                {
                    var subnet = SubnetOf(own.Address, own.PrefixLength);
                    IPAddress[] gateways = [.. card.GatewayAddresses.Select(gateway => gateway.Address).Where(gateway => gateway.AddressFamily == AddressFamily.InterNetwork)];
                    found.Add(new(network, [subnet], gateways.Length == 0 ? [Next(subnet.BaseAddress, 1)] : gateways, HasMailcow: await ResolveAsync("dovecot-mailcow") is not null, IsAttached: true));
                }
            }
        }

        return found;
    }

    public static async Task<IReadOnlyList<NetworkContainer>> ListContainersAsync(DockerNetwork network)
    {
        var subnet = network.Subnets[0];
        var count = (int)Math.Min(MostAddresses, (1L << (32 - subnet.PrefixLength)) - 2);
        var living = await Task.WhenAll(Enumerable.Range(1, count).Select(async index => await IsThereAsync(Next(subnet.BaseAddress, index)) ? Next(subnet.BaseAddress, index) : null));
        var containers = await Task.WhenAll(living.OfType<IPAddress>().Where(address => !network.Gateways.Contains(address)).Select(async address =>
            await FindNameAsync(address) is { } name ? new NetworkContainer(await ShortenAsync(name[..^Math.Min(name.Length, network.Name.Length + 1)], address), address, []) : null));
        return [.. containers.OfType<NetworkContainer>()];
    }

    /// <summary>
    /// Compose calls a container "project-service-1", and others in the network find it as "service" too. That name stays when the project has
    /// another one or the container is made anew.
    /// </summary>
    private static async Task<string> ShortenAsync(string name, IPAddress address)
    {
        var parts = name.Split('-', '_');
        for (var (first, start) = (1, parts[0].Length + 1); first < parts.Length - 1; start += parts[first].Length + 1, first++)
        {
            var service = name[start..^(parts[^1].Length + 1)];
            if (address.Equals(await ResolveAsync(service)))
            {
                return service;
            }
        }

        return name;
    }

    private static async Task<bool> IsThereAsync(IPAddress address)
    {
        using var limit = new CancellationTokenSource(Patience);
        using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(address, 993, limit.Token);
            return true;
        }
        catch (SocketException exception)
        {
            return exception.SocketErrorCode == SocketError.ConnectionRefused;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task<IPAddress?> ResolveAsync(string name)
    {
        using var limit = new CancellationTokenSource(Patience);
        try
        {
            return (await Dns.GetHostAddressesAsync(name, AddressFamily.InterNetwork, limit.Token)).FirstOrDefault();
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Asks Docker's name service who has an address (a PTR record). The usual way would look into /etc/hosts first, where every container finds
    /// itself without its network.
    /// </summary>
    private static async Task<string?> FindNameAsync(IPAddress address)
    {
        var question = new byte[128];
        question[1] = 1; // the id
        question[2] = 1; // recursion is welcome
        question[5] = 1; // one question
        var length = 12;
        foreach (var label in address.GetAddressBytes().Reverse().Select(part => $"{part}").Concat(["in-addr", "arpa"]))
        {
            question[length++] = (byte)label.Length;
            length += Encoding.ASCII.GetBytes(label, question.AsSpan(length));
        }

        length++;
        BinaryPrimitives.WriteUInt16BigEndian(question.AsSpan(length), 12);
        BinaryPrimitives.WriteUInt16BigEndian(question.AsSpan(length + 2), 1);
        length += 4;
        using var limit = new CancellationTokenSource(Patience);
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            await socket.ConnectAsync(NameService, limit.Token);
            await socket.SendAsync(question.AsMemory(0, length), limit.Token);
            var answer = new byte[1024];
            var size = await socket.ReceiveAsync(answer, limit.Token);
            return ReadName(answer.AsSpan(0, size), length);
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <param name="start">Where the question ends and the first answer begins.</param>
    /// <returns>The name in the first answer, or null if there is none.</returns>
    internal static string? ReadName(ReadOnlySpan<byte> answer, int start)
    {
        // The name of the record repeats the question, in full or as a pointer to it. Behind it: type, class, how long it counts, length.
        var at = start;
        while (at < answer.Length && answer[at] != 0 && (answer[at] & 0xC0) != 0xC0)
        {
            at += 1 + answer[at];
        }

        at += at < answer.Length && answer[at] != 0 ? 2 : 1;
        if (answer.Length < at + 10 || BinaryPrimitives.ReadUInt16BigEndian(answer[6..]) == 0 || BinaryPrimitives.ReadUInt16BigEndian(answer[at..]) != 12)
        {
            return null;
        }

        var name = new StringBuilder();
        at += 10;
        for (var jumps = 0; at < answer.Length && answer[at] != 0;)
        {
            if ((answer[at] & 0xC0) == 0xC0)
            {
                if (++jumps > 8 || at + 1 >= answer.Length)
                {
                    return null;
                }

                at = ((answer[at] & 0x3F) << 8) | answer[at + 1];
                continue;
            }

            if (at + 1 + answer[at] > answer.Length)
            {
                return null;
            }

            name.Append(name.Length == 0 ? "" : ".").Append(Encoding.ASCII.GetString(answer.Slice(at + 1, answer[at])));
            at += 1 + answer[at];
        }

        return name.Length == 0 ? null : name.ToString();
    }

    private static IPNetwork SubnetOf(IPAddress address, int prefix)
    {
        var bits = BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes()) & (prefix == 0 ? 0 : uint.MaxValue << (32 - prefix));
        return new(FromBits(bits), prefix);
    }

    private static IPAddress Next(IPAddress address, int distance) => FromBits(BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes()) + (uint)distance);

    private static IPAddress FromBits(uint bits)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, bits);
        return new(bytes);
    }
}
