using Cowlook.Core.Configuration;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Mail;

namespace Cowlook.Providers.Imap;

internal sealed class ImapMailStoreFactory(BackEndOptions backEnd, IProtocolTrace? trace = null) : IMailStoreFactory
{
    private readonly ServerConnector _connector = new(backEnd);

    public IMailStore Create() => new ImapMailStore(_connector, backEnd.Imap.Endpoint, trace);
}
