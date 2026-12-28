using Cowlook.Core.Configuration;
using Cowlook.Providers.Mailcow;
using Cowlook.Server.Configuration;
using Cowlook.Server.Logging;
using Cowlook.Server.Management;

namespace Cowlook.Server;

/// <summary>
/// The broker process: the same program with another verb, but without a database, without pages and without the unified API
/// (D-102). It alone reads mailcow's key and the client secret.
/// </summary>
internal static class BrokerHost
{
    private const int MaxRequestSize = 256 * 1024;

    /// <summary>The broker's own volume.</summary>
    public static string DirectoryOf(string rootDirectory) => $"{rootDirectory}/broker";

    /// <param name="isProbing">Only looks whether mailcow accepts it.</param>
    public static async Task<int> RunAsync(WebApplicationBuilder builder, CowlookOptions options, bool isProbing)
    {
        if (options.BackEnd is not { IsMailcow: true } backEnd)
        {
            Console.Error.WriteLine("The broker needs a back end of the type mailcow.");
            return ExitCodes.InvalidConfiguration;
        }

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = MaxRequestSize;
        });

        // Without a container around it, only the machine itself may ask.
        var address = options.Broker.Address;
        builder.WebHost.UseUrls($"http://{(address.IsLoopback ? "127.0.0.1" : "*")}:{address.Port}");
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddBroker(backEnd, options.Hosting, DirectoryOf(options.Storage.RootDirectory));
        if (isProbing)
        {
            return await ConnectionCheck.RunAsync(builder.Services, Console.Out);
        }

        builder.Services.AddSingleton(options.Storage);
        builder.Services.AddHostedService<BrokerListener>();
        builder.Services.AddHostedService<LogLevelWatcher>();

        await using var app = builder.Build();
        app.MapBroker(SecretReader.Read(options.Broker.TokenFile));
        await app.RunAsync();
        return Environment.ExitCode;
    }
}
