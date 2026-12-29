using System.Net.Http;
using Cowlook.Core.Calendar;
using Cowlook.Core.Configuration;
using Cowlook.Core.Contacts;
using Cowlook.Core.Credentials;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Providers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Graph;

/// <summary>The only way into this assembly.</summary>
public static class GraphServiceCollectionExtensions
{
    private const int MaxAnswerBytes = 256 * 1024;

    /// <summary>One page of events with their descriptions.</summary>
    private const int MaxPageBytes = 32 * 1024 * 1024;

    /// <param name="readSecret">Null if the file cannot be read.</param>
    public static IServiceCollection AddMicrosoftAccounts(this IServiceCollection services, MailServers servers, HostingOptions hosting, Func<SecretFile, string?> readSecret)
    {
        var options = servers.Linkable.Where(server => server.OAuth is not null).ToDictionary(server => server.Id, server => server.OAuth!, StringComparer.Ordinal);
        return services.AddSingleton<IOAuthClient>(provider => new OAuthClient(options, hosting,
            CreateHttp(TimeSpan.FromSeconds(20), MaxAnswerBytes), readSecret, provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ILogger<OAuthClient>>()));
    }

    /// <summary>Calendars, contacts and tasks at Microsoft Graph, beside those of all other servers. Their factory has to be registered before.</summary>
    public static IServiceCollection AddMicrosoftGraph(this IServiceCollection services, MailServers servers)
    {
        var others = services.Single(service => service.ServiceType == typeof(IGroupwareProviderFactory));
        var addresses = servers.Linkable.Where(server => server.Graph is not null).ToDictionary(server => server.Id, server => server.Graph!, StringComparer.Ordinal);
        services.Remove(others);
        return services.AddSingleton<IGroupwareProviderFactory>(provider => new GraphProviderFactory((IGroupwareProviderFactory)others.ImplementationFactory!(provider), addresses,
            CreateHttp(TimeSpan.FromSeconds(60), MaxPageBytes), provider.GetRequiredService<ICalendarObjectParser>(), provider.GetRequiredService<IContactCardParser>(), provider.GetRequiredService<ITimeZoneCatalog>(), provider.GetService<IProtocolTrace>()));
    }

    private static HttpClient CreateHttp(TimeSpan timeout, int maxBytes) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = System.Net.DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(10)
    })
    { Timeout = timeout, MaxResponseContentBufferSize = maxBytes };
}
