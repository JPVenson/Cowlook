using System.Runtime.Versioning;
using Cowlook.Core.Configuration;
using Cowlook.Core.Mail;
using Cowlook.Persistence;
using Cowlook.Providers.Mailcow;
using Cowlook.Server.Configuration;

namespace Cowlook.Server.Setup;

/// <summary>
/// The check of <c>check-config --probe</c> for both processes at once. Database and broker are left out: they are started afterwards,
/// and there is nothing about them that could be set up wrong here.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal static class SetupCheck
{
    /// <returns>What was tried, or null if the settings themselves are wrong. That is written down then.</returns>
    public static async Task<IReadOnlyList<ServiceProbe>?> RunAsync(SetupFiles files, TextWriter output)
    {
        var results = new List<ServiceProbe>();
        foreach (var process in new[] { ConfigurationProcess.Broker, ConfigurationProcess.Server })
        {
            if (await ProbeAsync(files, process, output) is not { } found)
            {
                return null;
            }

            results.AddRange(found);
        }

        ConnectionCheck.Write(output, results, endsProcess: false);
        return results;
    }

    private static async Task<IReadOnlyList<ServiceProbe>?> ProbeAsync(SetupFiles files, ConfigurationProcess process, TextWriter output)
    {
        var view = files.CreateView(process);
        try
        {
            // Nothing but the files: what is in the environment of this container is not in that of the others.
            var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = Environments.Production });
            using var report = new StringWriter();
            var arguments = new StartupArguments(IsCheckOnly: true, $"{view.FullName}/config/cowlook.json", view.FullName, process, PrintsSettings: false, IsStrict: false);
            if (!StartupConfiguration.TryLoad(builder.Configuration, builder.Environment, arguments, report, out var options))
            {
                output.Write(report.ToString().Replace($"{view.FullName}/secrets", process == ConfigurationProcess.Broker ? "secrets/broker" : "secrets/server", StringComparison.Ordinal)
                    .Replace($"{view.FullName}/", "", StringComparison.Ordinal));
                return null;
            }

            if (options.BackEnd is not { IsMailcow: true } backEnd)
            {
                output.WriteLine("The settings name no back end of the type mailcow.");
                return null;
            }

            var services = builder.Services;
            services.AddLogging();
            if (process == ConfigurationProcess.Broker)
            {
                services.AddSingleton(TimeProvider.System);
                services.AddBroker(backEnd, options.Hosting, BrokerHost.DirectoryOf(view.FullName));
            }
            else
            {
                // As the server does it. Nobody asks the database here.
                var servers = new MailServers(backEnd, options.LinkableServers);
                services.AddCowlookPersistence(options.Storage.ConnectionString);
                services.AddCowlookServices(options, isDevelopment: false);
                services.AddMail(options, servers);
                services.AddGroupware(options, servers);
            }

            return await ConnectionCheck.ProbeServersAsync(services);
        }
        finally
        {
            // The links go, and not what they lead to.
            view.Delete(recursive: true);
        }
    }
}
