using System.Net;
using System.Net.Sockets;

namespace Cowlook.Server.Setup;

/// <summary>Finds out where mailcow is, before anybody is asked. It looks at certificates only and sends nothing.</summary>
internal static class MailcowFinder
{
    private const int Https = 443, Imaps = 993, Submissions = 465, ManageSieve = 4190;
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(4);

    /// <summary>Where mailcow's web server is as well, if port 443 belongs to another proxy.</summary>
    private static readonly int[] WebPorts = [Https, 8443];

    public static async Task<MailcowPlace> LocateAsync(string host, IPAddress? gateway)
    {
        var resolving = ResolveAsync(host);
        var shown = gateway is null ? [null, null] : await Task.WhenAll(ShownCertificate.ReadAsync($"{gateway}", Https, [host]), ShownCertificate.ReadAsync($"{gateway}", Imaps, [host]));
        var address = await resolving;

        // Only the pages would also be here if a proxy of this host stood in front of a mailcow elsewhere.
        return shown is [{ Name: not null } pages, { Name: not null } mail] ? new(IsHere: true, ServesPages: pages.Thumbprint == mail.Thumbprint, address) : new(IsHere: false, ServesPages: false, address);
    }

    /// <summary>Which container of a network offers which service. The port says what it is, and the certificate whose.</summary>
    /// <param name="host">The name of mailcow, which its certificate carries.</param>
    public static async Task<IReadOnlyDictionary<MailcowService, ServicePlace>> FindAsync(IReadOnlyList<NetworkContainer> containers, string host)
    {
        var candidates = await Task.WhenAll(containers.SelectMany(container => PortsOf(container).Select(port => LookAsync(container, port.Service, port.Number, host))));
        var found = candidates.OfType<Candidate>().GroupBy(candidate => candidate.Service)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(candidate => candidate.Rank).ThenBy(candidate => candidate.Place.Host, StringComparer.Ordinal).First().Place);
        if (found.TryGetValue(MailcowService.Web, out var web))
        {
            found[MailcowService.Dav] = web;
        }

        return found;
    }

    private static IEnumerable<(MailcowService Service, int Number)> PortsOf(NetworkContainer container) =>
    [
        (MailcowService.Imap, Imaps), (MailcowService.Smtp, Submissions), (MailcowService.Sieve, ManageSieve),

        // HTTPS_PORT of mailcow is also the port inside of its network.
        .. WebPorts.Concat(container.Name.Contains("nginx", StringComparison.OrdinalIgnoreCase) ? container.Ports : []).Except([Imaps, Submissions, ManageSieve]).Distinct().Select(port => (MailcowService.Web, port))
    ];

    private static async Task<Candidate?> LookAsync(NetworkContainer container, MailcowService service, int port, string host)
    {
        if (await ShownCertificate.ReadAsync($"{container.Address}", port, [host], isSieve: service == MailcowService.Sieve) is not { } shown)
        {
            return null;
        }

        // Many containers have web pages. Without a certificate for mailcow only the name can tell that these are the right ones.
        var isMailcow = container.Name.Contains("mailcow", StringComparison.OrdinalIgnoreCase);
        return service == MailcowService.Web && shown.Name is null && !isMailcow ? null
            : new(service, new(container.Name, port), (shown.Name is null ? 0 : 4) + (shown.IsTrusted ? 2 : 0) + (isMailcow ? 1 : 0));
    }

    private static async Task<string?> ResolveAsync(string host)
    {
        using var limit = new CancellationTokenSource(TimeLimit);
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, limit.Token);
            return (addresses.FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork) ?? addresses.FirstOrDefault())?.ToString();
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            return null;
        }
    }

    private sealed record Candidate(MailcowService Service, ServicePlace Place, int Rank);
}
