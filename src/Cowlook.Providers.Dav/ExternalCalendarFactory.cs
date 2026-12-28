using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Calendars;
using Cowlook.Providers.Dav.Protocol;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Dav;

/// <param name="trustedRoots">For tests: the authority of a server that has its own.</param>
internal sealed class ExternalCalendarFactory(
    CalendarObjectParser parser, ILogger<DavClient> logger, Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> connect,
    X509Certificate2Collection? trustedRoots = null) : IExternalCalendarFactory
{
    private const string SogoPath = "/SOGo/dav/";

    /// <summary>Shorter than for the own server, because somebody else's calendars wait for the answer.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>An answer is held in memory as a whole, and nobody vouches for this server.</summary>
    private const int MaxResponseBytes = 10 * 1024 * 1024;

    public async Task<IExternalCalendars> OpenAsync(Uri address, GroupwareCredential credential, CancellationToken cancellationToken)
    {
        var first = Connect(address, credential);
        try
        {
            var homes = await first.Session.GetHomesAsync(cancellationToken);
            if (FindBetterAddress(address, homes) is not { } better)
            {
                return first;
            }

            var second = Connect(better, credential);
            first.Dispose();
            first = second;
            await second.Session.GetHomesAsync(cancellationToken);
            return second;
        }
        catch
        {
            first.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Large servers spread their users over several hosts and say so only after the sign-in. SOGo reveals itself by its path, and then
    /// is spoken to in its own way.
    /// </summary>
    internal static Uri? FindBetterAddress(Uri address, DavHomes homes) => homes switch
    {
        { CalendarHomes.Count: 0, CalendarHomeElsewhere: { } other } => HasSameDomain(address, other)
            ? other
            : throw new ProviderException(ProviderErrorKind.Rejected, "The server names calendars on a host of somebody else. That is not followed."),
        { Principal: { } principal } when IndexOfSogo(address.AbsolutePath) < 0 && IndexOfSogo(principal) is >= 0 and var index =>
            new(address, principal[..(index + SogoPath.Length)]),
        _ => null
    };

    private static int IndexOfSogo(string path) => path.IndexOf(SogoPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the other host is a neighbour of the first one, or below it.</summary>
    private static bool HasSameDomain(Uri first, Uri other)
    {
        var domain = first.IdnHost[(first.IdnHost.IndexOf('.', StringComparison.Ordinal) + 1)..];
        return other.Scheme == Uri.UriSchemeHttps && other.UserInfo.Length == 0 && first.HostNameType == UriHostNameType.Dns
            && (other.IdnHost.EndsWith("." + first.IdnHost, StringComparison.OrdinalIgnoreCase)
                || (domain.Contains('.', StringComparison.Ordinal) && other.IdnHost.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase)));
    }

    private Connection Connect(Uri address, GroupwareCredential credential)
    {
        var sogo = IndexOfSogo(address.AbsolutePath);
        var options = new DavOptions
        {
            BaseUrl = sogo < 0 ? address : new(address, address.AbsolutePath[..(sogo + SogoPath.Length)]),
            Dialect = sogo < 0 ? DavDialect.Generic : DavDialect.Sogo,
            Timeout = Timeout,
            MaxConcurrentRequests = 2,
            MaxResponseBytes = MaxResponseBytes,
            Connect = connect,
            TrustedRoots = trustedRoots
        };
        try
        {
            options = options.Validate();
        }
        catch (ArgumentException exception)
        {
            throw new ProviderException(ProviderErrorKind.Rejected, exception.Message, innerException: exception);
        }

        var client = new DavClient(options, logger);
        var session = new DavSession(client, DavProfile.For(options.Dialect), new(credential.LoginName, new FixedCredential(credential)));
        return new(client, session, new CalendarProvider(session, options, parser));
    }

    private sealed class Connection(DavClient client, DavSession session, ICalendarProvider provider) : IExternalCalendars
    {
        public DavSession Session => session;

        public ICalendarProvider Provider => provider;

        public void Dispose() => client.Dispose();
    }

    private sealed class FixedCredential(GroupwareCredential credential) : IGroupwareCredentialSource
    {
        public ValueTask<GroupwareCredential> GetAsync(CancellationToken cancellationToken) => new(credential);

        /// <summary>Only the person who entered it can do something about it.</summary>
        public ValueTask ReportRejectedAsync(GroupwareCredential used, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
