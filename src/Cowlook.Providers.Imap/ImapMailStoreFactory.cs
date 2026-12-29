using Cowlook.Core.Configuration;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Mail;

namespace Cowlook.Providers.Imap;

internal sealed class ImapMailStoreFactory(MailServers servers, IProtocolTrace? trace = null) : IMailStoreFactory
{
    private readonly ServerConnectors _connectors = new(servers);

    public IMailStore Create() => new ImapMailStore(_connectors, trace);
}
