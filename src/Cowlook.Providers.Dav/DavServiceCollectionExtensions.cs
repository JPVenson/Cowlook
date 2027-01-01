using System.Net.Http;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Mail;
using Cowlook.Core.Providers;
using Cowlook.Core.Sogo;
using Cowlook.Providers.Dav.Calendars;
using Cowlook.Providers.Dav.Contacts;
using Cowlook.Providers.Dav.Protocol;
using Cowlook.Providers.Dav.Recurrence;
using Cowlook.Providers.Dav.Zones;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Dav;

/// <summary>The only way into this assembly. Everything behind the interfaces of Core is internal.</summary>
public static class DavServiceCollectionExtensions
{
    /// <summary>
    /// Registers calendars, tasks and address books of some servers: <see cref="IGroupwareProviderFactory"/>, the readers and
    /// editors of calendar objects and contacts, and the occurrence builder. All are singletons and safe for parallel use.
    /// </summary>
    /// <param name="servers">By the id of the back end, the own one first.</param>
    /// <exception cref="ArgumentException">An option is not usable, for example an address without TLS.</exception>
    public static IServiceCollection AddCowlookDav(this IServiceCollection services, IReadOnlyList<KeyValuePair<string, DavOptions>> servers)
    {
        services.AddLogging();
        services.TryAddSingleton(TimeProvider.System);
        var valid = servers.Select((server, index) => (server.Key, Options: server.Value.Validate(), Label: index == 0 ? "" : $" {server.Key}")).ToArray();
        var options = valid.ToDictionary(server => server.Key, server => server.Options, StringComparer.Ordinal);
        services.AddSingleton<IGroupwareProviderFactory>(provider => new GroupwareProviderFactory(options, provider.GetRequiredService<CalendarObjectParser>(),
            provider.GetRequiredService<ILogger<DavClient>>(), provider.GetService<IProtocolTrace>()));
        services.AddSingleton<ISogoSettingsSource>(new SogoSettingsSource(options));
        foreach (var server in valid)
        {
            services.AddSingleton<IMailServerProbe>(new DavProbe(server.Options, server.Label));
        }

        services.AddSingleton<TimeZoneCatalog>();
        services.AddSingleton<ITimeZoneCatalog>(provider => provider.GetRequiredService<TimeZoneCatalog>());
        services.AddSingleton<RecurrenceExpander>();
        services.AddSingleton<IRecurrenceExpander>(provider => provider.GetRequiredService<RecurrenceExpander>());
        services.AddSingleton<OccurrenceBuilder>();
        services.AddSingleton<CalendarObjectParser>();
        services.AddSingleton<ICalendarObjectParser>(provider => provider.GetRequiredService<CalendarObjectParser>());
        services.AddSingleton<ICalendarObjectEditor, CalendarObjectEditor>();
        services.AddSingleton<ICalendarFeedReader, CalendarFeedReader>();
        services.AddSingleton<ICalendarFileWriter, CalendarFileWriter>();
        services.AddSingleton<IContactCardParser, ContactCardParser>();
        services.AddSingleton<IContactCardEditor, ContactCardEditor>();
        services.AddSingleton<IContactFileReader, ContactFileReader>();
        return services;
    }

    /// <summary>Registers <see cref="IExternalCalendarFactory"/>. It needs what <see cref="AddCowlookDav"/> registers.</summary>
    /// <param name="connect">Opens every connection and refuses addresses that a person must not reach through this server.</param>
    public static IServiceCollection AddExternalCalendars(
        this IServiceCollection services, Func<IServiceProvider, Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>>> connect) =>
        services.AddSingleton<IExternalCalendarFactory>(provider => new ExternalCalendarFactory(
            provider.GetRequiredService<CalendarObjectParser>(), provider.GetRequiredService<ILogger<DavClient>>(), connect(provider)));
}
