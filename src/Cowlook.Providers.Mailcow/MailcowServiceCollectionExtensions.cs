using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Mail;
using Cowlook.Providers.Mailcow.Api;
using Cowlook.Providers.Mailcow.Broker;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Cowlook.Providers.Mailcow;

/// <summary>The two ways into this assembly: the server gets a client, the broker process gets everything else.</summary>
public static class MailcowServiceCollectionExtensions
{
    /// <summary>For the server. It learns nothing but the address of the broker and the shared token.</summary>
    public static IServiceCollection AddBrokerClient(this IServiceCollection services, BrokerOptions broker, string token) =>
        services.AddSingleton<IBroker>(_ => new BrokerClient(broker.Address, token));

    /// <summary>For the broker process alone.</summary>
    /// <param name="directory">The broker's own volume.</param>
    public static IServiceCollection AddBroker(
        this IServiceCollection services, BackEndOptions backEnd, HostingOptions hosting, string directory)
    {
        var http = MailcowHttp.CreateClient(backEnd);
        services.AddSingleton(backEnd);
        services.AddSingleton(backEnd.Mailcow);
        services.AddSingleton(new MailcowOAuthClient(http, backEnd, hosting));
        services.AddSingleton<IMailcowApi>(new MailcowApi(http, backEnd));
        services.AddSingleton(_ => new GrantList(directory));
        services.AddSingleton<SignInGate>();
        services.AddSingleton<GrantKeeper>();
        services.AddSingleton<IGrantSweeper, GrantSweeper>();
        services.AddSingleton<SenderDirectory>();
        services.AddSingleton<QuarantineDesk>();
        services.AddSingleton<TemporaryAddressDesk>();
        services.AddSingleton<ProtectionDesk>();
        services.AddSingleton<RoomDesk>();
        services.AddSingleton<FetchDesk>();
        services.AddSingleton<IMailServerProbe, MailcowProbe>();
        services.AddHostedService<BrokerWorker>();
        services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, BrokerJson.Default));
        return services;
    }

    public static void MapBroker(this IEndpointRouteBuilder routes, string token) => BrokerEndpoints.Map(routes, token);
}
