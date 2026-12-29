using System.Net.Http;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Graph;

/// <summary>The only way into this assembly.</summary>
public static class GraphServiceCollectionExtensions
{
    private const int MaxAnswerBytes = 256 * 1024;

    /// <param name="readSecret">Null if the file cannot be read.</param>
    public static IServiceCollection AddMicrosoftAccounts(this IServiceCollection services, MailServers servers, HostingOptions hosting, Func<SecretFile, string?> readSecret)
    {
        var options = servers.Linkable.Where(server => server.OAuth is not null).ToDictionary(server => server.Id, server => server.OAuth!, StringComparer.Ordinal);
        return services.AddSingleton<IOAuthClient>(provider => new OAuthClient(options, hosting,
            new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(10) })
            {
                Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = MaxAnswerBytes
            }, readSecret, provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ILogger<OAuthClient>>()));
    }
}
