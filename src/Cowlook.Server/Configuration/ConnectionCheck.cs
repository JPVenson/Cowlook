using System.Data.Common;
using Cowlook.Core.Broker;
using Cowlook.Core.Mail;
using Cowlook.Persistence;
using Cowlook.Server.Services.Development;

namespace Cowlook.Server.Configuration;

/// <summary>
/// Does <c>check-config --probe</c>: whether everything the configuration names can be reached (architecture/12, sections 6.1 and 6.3).
/// It starts nothing, signs nobody in and changes nothing.
/// </summary>
internal static class ConnectionCheck
{
    private const string Database = "database";
    private const string Broker = "broker";
    private static readonly TimeSpan DatabaseTimeLimit = TimeSpan.FromSeconds(15);

    /// <param name="services">Everything the process would start with. What is not among it is not checked.</param>
    /// <returns>The exit code of the process.</returns>
    public static async Task<int> RunAsync(IServiceCollection services, TextWriter output)
    {
        // Only what is asked for here comes into being, and nothing that would work in the background.
        await using var provider = services.BuildServiceProvider();
        var checks = provider.GetServices<IMailServerProbe>().Select(probe => probe.ProbeAsync(CancellationToken.None)).ToList();
        if (services.Any(service => service.ServiceType == typeof(IDatabaseStartup)))
        {
            checks.Add(CheckDatabaseAsync(provider));
        }

        if (services.Any(service => service.ServiceType == typeof(IBroker) && service.ImplementationType != typeof(DevelopmentBroker)))
        {
            checks.Add(CheckBrokerAsync(provider.GetRequiredService<IBroker>()));
        }

        var results = (await Task.WhenAll(checks)).SelectMany(results => results).ToList();
        Write(output, results);
        return results.All(result => result.Problem is null) ? ExitCodes.Success : ExitCodes.Unavailable;
    }

    internal static void Write(TextWriter output, IReadOnlyCollection<ServiceProbe> results)
    {
        output.WriteLine("Connections:");
        foreach (var result in results.OrderBy(result => result.Problem is null).ThenBy(CodeOf, StringComparer.Ordinal))
        {
            output.WriteLine(result.Problem is null
                ? $"  ok       {result.Service,-14} {result.Endpoint}"
                : $"{(result.Service == Database ? 'E' : 'W')} {CodeOf(result)} {result.Service,-14} {(result.Endpoint.Length == 0 ? "" : $"{result.Endpoint}: ")}{result.Problem}");
        }

        var failed = results.Count(result => result.Problem is not null);
        output.WriteLine(failed == 0 ? $"Result: all {results.Count} work." : $"Result: {failed} of {results.Count} do not work (exit code {ExitCodes.Unavailable}).");
    }

    /// <summary>Documented in architecture/12, section 6.2.</summary>
    private static string CodeOf(ServiceProbe result) => (result.Service, result.Failure) switch
    {
        (_, ProbeFailure.None) => "",
        (Database, ProbeFailure.Unexpected) => "PRB501",
        (Database, _) => "PRB500",
        (Broker, _) => "PRB519",
        (_, ProbeFailure.UnknownName) => "PRB510",
        (_, ProbeFailure.NoConnection) => "PRB511",
        (_, ProbeFailure.Certificate) => "PRB512",
        (_, ProbeFailure.KeyRefused) => "PRB520",
        (_, ProbeFailure.ClientRefused) => "PRB521",
        _ => "PRB513"
    };

    private static async Task<IReadOnlyList<ServiceProbe>> CheckDatabaseAsync(IServiceProvider provider)
    {
        const string Endpoint = "PostgreSQL";
        using var limit = new CancellationTokenSource(DatabaseTimeLimit);
        try
        {
            await using var scope = provider.CreateAsyncScope();
            var (applied, newest) = await scope.ServiceProvider.GetRequiredService<IDatabaseStartup>().GetSchemaAsync(limit.Token);
            return
            [
                applied is null ? new(Database, $"{Endpoint}, empty: the first start fills it")
                    : applied == newest ? new(Database, $"{Endpoint}, schema {applied}")

                    // The names begin with the time they were made.
                    : string.CompareOrdinal(applied, newest) < 0 ? new(Database, $"{Endpoint}, schema {applied}: the next start brings it up to date")
                    : new(Database, Endpoint, $"the schema {applied} is newer than this build, which knows {newest}", ProbeFailure.Unexpected)
            ];
        }
        catch (Exception exception) when (exception is DbException or OperationCanceledException or InvalidOperationException { InnerException: DbException })
        {
            return [new(Database, Endpoint, exception is OperationCanceledException ? "no answer in time" : (exception.InnerException as DbException ?? exception).Message, ProbeFailure.NoConnection)];
        }
    }

    private static async Task<IReadOnlyList<ServiceProbe>> CheckBrokerAsync(IBroker broker)
    {
        try
        {
            // Nobody has this one. The question needs the token and has no effect.
            await broker.CheckAsync("cowlook-check", CancellationToken.None);
            return [new(Broker, "answers and accepts the token")];
        }
        catch (BrokerUnavailableException exception)
        {
            return [new(Broker, "", exception.Message, ProbeFailure.NoConnection)];
        }
    }
}
