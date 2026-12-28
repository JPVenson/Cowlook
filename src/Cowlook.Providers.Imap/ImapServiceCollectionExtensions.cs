using Cowlook.Core.Configuration;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Mail;
using Microsoft.Extensions.DependencyInjection;

namespace Cowlook.Providers.Imap;

/// <summary>The only way into this assembly.</summary>
public static class ImapServiceCollectionExtensions
{
    public static IServiceCollection AddImapProvider(this IServiceCollection services, BackEndOptions backEnd) =>
        services.AddSingleton<IMailStoreFactory>(provider => new ImapMailStoreFactory(backEnd, provider.GetService<IProtocolTrace>()))
            .AddSingleton<IMailTransport>(provider => new SmtpTransport(new ServerConnector(backEnd), backEnd.Smtp, provider.GetService<IProtocolTrace>()))
            .AddSingleton<IMailServerProbe>(new MailServerProbe(backEnd, new ServerConnector(backEnd)));
}
