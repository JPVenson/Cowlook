using System.Net;
using System.Net.Sockets;
using Cowlook.Core.Configuration;

namespace Cowlook.Integration.Tests;

/// <summary>Makes a server of the tests reachable at another address of this machine, byte for byte.</summary>
internal sealed class Passage : IDisposable
{
    private readonly TcpListener _listener;
    private readonly EndpointOptions _target;

    public Passage(IPAddress address, EndpointOptions target)
    {
        (_listener, _target) = (new(address, 0), target);
        _listener.Start();
        _ = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Dispose() => _listener.Dispose();

    private async Task AcceptAsync()
    {
        while (true)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync();
                _ = Task.Run(() => ConnectAsync(client));
            }
            catch (Exception exception) when (exception is ObjectDisposedException or SocketException)
            {
                return;
            }
        }
    }

    private async Task ConnectAsync(TcpClient client)
    {
        using var near = client;
        using var far = new TcpClient();
        try
        {
            await far.ConnectAsync(_target.Host, _target.Port);
            await Task.WhenAny(near.GetStream().CopyToAsync(far.GetStream()), far.GetStream().CopyToAsync(near.GetStream()));
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            // One of both has gone, and so does the other.
        }
    }
}
