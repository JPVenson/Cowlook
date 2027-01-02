using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Cowlook.Server.Services.Dmarc;

/// <summary>Asks the name servers of this machine, and nobody else. What can be asked for are names below a domain, so a stranger cannot make it connect to anything.</summary>
internal sealed class DnsTexts : IDnsTexts
{
    private const int Port = 53;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    public async Task<IReadOnlyList<string>?> FindAsync(string name, CancellationToken cancellationToken)
    {
        foreach (var server in ListServers())
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(Patience);
            try
            {
                if (await AskAsync(new(server, Port), name, limit.Token) is { } texts)
                {
                    return texts;
                }
            }
            catch (Exception exception) when (exception is SocketException or IOException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                // The next one may know.
            }
        }

        return null;
    }

    internal static async Task<IReadOnlyList<string>?> AskAsync(IPEndPoint server, string name, CancellationToken cancellationToken)
    {
        var question = DnsMessage.AskForText((ushort)RandomNumberGenerator.GetInt32(ushort.MaxValue + 1), name);
        using (var udp = new UdpClient(server.AddressFamily))
        {
            // Connected, so that answers of others do not count.
            udp.Connect(server);
            await udp.SendAsync(question, cancellationToken);
            var texts = DnsMessage.ReadTexts((await udp.ReceiveAsync(cancellationToken)).Buffer, question, out var isCut);
            if (!isCut)
            {
                return texts;
            }
        }

        using var tcp = new TcpClient(server.AddressFamily);
        await tcp.ConnectAsync(server, cancellationToken);
        await using var stream = tcp.GetStream();
        var framed = new byte[question.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(framed, (ushort)question.Length);
        question.CopyTo(framed, 2);
        await stream.WriteAsync(framed, cancellationToken);
        var size = new byte[2];
        await stream.ReadExactlyAsync(size, cancellationToken);
        var answer = new byte[BinaryPrimitives.ReadUInt16BigEndian(size)];
        await stream.ReadExactlyAsync(answer, cancellationToken);
        return DnsMessage.ReadTexts(answer, question, out _);
    }

    private static IEnumerable<IPAddress> ListServers() => NetworkInterface.GetAllNetworkInterfaces().Where(network => network.OperationalStatus == OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback)
        .SelectMany(network => network.GetIPProperties().DnsAddresses).Distinct().Take(3);
}
