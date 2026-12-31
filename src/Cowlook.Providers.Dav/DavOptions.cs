using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Configuration;

namespace Cowlook.Providers.Dav;

/// <summary>One server for calendars and address books.</summary>
public sealed record DavOptions
{
    /// <summary>
    /// The root of the DAV service, for mailcow <c>https://{host}/SOGo/dav/</c>. No request ever goes to another host.
    /// Without TLS only the own machine is accepted.
    /// </summary>
    public required Uri BaseUrl { get; init; }

    public DavDialect Dialect { get; init; } = DavDialect.Sogo;

    /// <summary>For all accounts together. SOGo has 20 workers, which it shares with every phone.</summary>
    public int MaxConcurrentRequests { get; init; } = 4;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    public int MultigetBatchSize { get; init; } = 50;

    /// <summary>Of one answer, after decompression.</summary>
    public int MaxResponseBytes { get; init; } = 32 * 1024 * 1024;

    /// <summary>Of one calendar object or contact.</summary>
    public int MaxObjectBytes { get; init; } = 2 * 1024 * 1024;

    /// <summary>Authorities to trust instead of those of the system. For servers with a certificate of their own.</summary>
    public X509Certificate2Collection? TrustedRoots { get; init; }

    /// <summary>Opens every connection instead of the usual way, for a server whose address nobody has checked.</summary>
    public Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>>? Connect { get; init; }

    /// <summary>Where the server of <see cref="BaseUrl"/> is, if that is not where the address leads. Not together with <see cref="Connect"/>.</summary>
    public EndpointOptions? Endpoint { get; init; }

    /// <exception cref="ArgumentException">A value is not usable.</exception>
    internal DavOptions Validate()
    {
        if (!BaseUrl.IsAbsoluteUri || !(BaseUrl.Scheme == Uri.UriSchemeHttps || (BaseUrl.Scheme == Uri.UriSchemeHttp && BaseUrl.IsLoopback))
            || BaseUrl.UserInfo.Length != 0 || BaseUrl.Query.Length != 0 || BaseUrl.Fragment.Length != 0)
        {
            throw new ArgumentException("The address of the DAV service has to be an https address without a user name or a query.", nameof(BaseUrl));
        }

        if (MaxConcurrentRequests < 1 || MultigetBatchSize < 1 || MaxResponseBytes < 1 || MaxObjectBytes < 1 || Timeout <= TimeSpan.Zero)
        {
            throw new ArgumentException("The limits of the DAV client have to be positive.");
        }

        return BaseUrl.AbsolutePath.EndsWith('/') ? this : this with { BaseUrl = new(BaseUrl.AbsoluteUri + "/") };
    }
}
