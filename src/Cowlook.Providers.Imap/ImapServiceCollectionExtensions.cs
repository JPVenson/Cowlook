using Cowlook.Core.Configuration;
using Cowlook.Core.Mail;
using Microsoft.Extensions.DependencyInjection;

namespace Cowlook.Providers.Imap;

/// <summary>The only way into this assembly.</summary>
public static class ImapServiceCollectionExtensions
{
    public static IServiceCollection AddImapProvider(this IServiceCollection services, BackEndOptions backEnd) =>
        services.AddSingleton<IMailStoreFactory>(new ImapMailStoreFactory(backEnd))
            .AddSingleton<IMailTransport>(new SmtpTransport(new ServerConnector(backEnd), backEnd.Smtp))
            .AddSingleton<IMailServerProbe>(new MailServerProbe(backEnd, new ServerConnector(backEnd)));
}
