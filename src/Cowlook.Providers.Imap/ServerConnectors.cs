using System.Collections.Concurrent;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;

namespace Cowlook.Providers.Imap;

/// <summary>
/// Finds the server a credential belongs to. Nobody else chooses where a connection goes, so a password never reaches another server than
/// its own.
/// </summary>
internal sealed class ServerConnectors(MailServers servers)
{
    private readonly ConcurrentDictionary<string, ServerConnector> _connectors = new(StringComparer.Ordinal);

    /// <exception cref="BackEndUnavailableException">The operator has taken the server out of the configuration.</exception>
    public ServerConnector Get(string backEndId) => servers.Find(backEndId) is { } server ? _connectors.GetOrAdd(backEndId, _ => new(server))
        : throw new BackEndUnavailableException($"The configuration does not name the back end \"{backEndId}\" any more.");
}
