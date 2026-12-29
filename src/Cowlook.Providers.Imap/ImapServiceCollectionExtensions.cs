using Cowlook.Core.Configuration;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Mail;
using Microsoft.Extensions.DependencyInjection;

namespace Cowlook.Providers.Imap;

/// <summary>The only way into this assembly.</summary>
public static class ImapServiceCollectionExtensions
{
    public static IServiceCollection AddImapProvider(this IServiceCollection services, MailServers servers)
    {
        services.AddSingleton<IMailStoreFactory>(provider => new ImapMailStoreFactory(servers, provider.GetService<IProtocolTrace>()))
            .AddSingleton<IMailTransport>(provider => new SmtpTransport(new ServerConnectors(servers), provider.GetService<IProtocolTrace>()))
            .AddSingleton<IMailServerProbe>(new MailServerProbe(new ServerConnector(servers.Own), label: ""));
        foreach (var server in servers.Linkable)
        {
            services.AddSingleton<IMailServerProbe>(new MailServerProbe(new ServerConnector(server), $" {server.Id}"));
        }

        return services;
    }
}
