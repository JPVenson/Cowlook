using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Cowlook.Server.Management;

/// <summary>
/// Where the commands of the operator reach the running server. It is a socket in the file system and not a port: nothing
/// outside of the machine can ever reach it, neither can a page in a browser, and only the user of the server may open it.
/// </summary>
internal static class ManagementSocket
{
    /// <summary>
    /// The path of a socket may have about a hundred characters, and the root directory may be a share that has no sockets.
    /// So it is in the directory for temporary files, named after the root directory.
    /// </summary>
    public static string PathFor(string rootDirectory) => Path.Combine(Path.GetTempPath(),
        $"cowlook-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory)))))[..12]}.sock");

    public static async ValueTask<Stream> ConnectAsync(string path, CancellationToken cancellationToken)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
