using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Cowlook.Contracts;
using Cowlook.Server.Components;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace Cowlook.Server.Http;

/// <summary>One policy per class of endpoint (architecture/05, section 3.12).</summary>
internal static class RateLimits
{
    public const string Read = nameof(Read);
    public const string Write = nameof(Write);
    public const string Diagnostics = nameof(Diagnostics);
    public const string SignIn = nameof(SignIn);
    public const string Content = nameof(Content);
    public const string Send = nameof(Send);

    /// <summary>A whole folder, calendar or address book at once.</summary>
    public const string Export = nameof(Export);

    /// <summary>Whatever lets this server speak to an address, or try a password, that the caller has chosen.</summary>
    public const string Connect = nameof(Connect);

    /// <summary>Published calendars and keys. Programs come every hour or so, and somebody who guesses addresses comes more often.</summary>
    public const string Published = nameof(Published);

    private const string UnknownAddress = "unknown";

    public static void Configure(RateLimiterOptions options)
    {
        options.AddPolicy(Read, http => Limit(CallerOf(http), permits: 600, TimeSpan.FromMinutes(1)));
        options.AddPolicy(Write, http => Limit(CallerOf(http), permits: 300, TimeSpan.FromMinutes(1)));
        options.AddPolicy(Content, http => Limit(CallerOf(http), permits: 1200, TimeSpan.FromMinutes(1)));
        options.AddPolicy(Send, http => Limit(CallerOf(http), permits: 30, TimeSpan.FromMinutes(1)));
        options.AddPolicy(Export, http => Limit(CallerOf(http), permits: 20, TimeSpan.FromMinutes(1)));
        options.AddPolicy(Connect, http => Limit(CallerOf(http), permits: 20, TimeSpan.FromMinutes(1)));
        options.AddPolicy(Diagnostics, http => Limit(CallerOf(http), permits: 10, TimeSpan.FromMinutes(1)));
        options.AddPolicy(Published, http => Limit(AddressOf(http), permits: 60, TimeSpan.FromMinutes(1)));
        options.AddPolicy(SignIn, http => Limit(AddressOf(http), permits: 30, TimeSpan.FromMinutes(10)));
        options.OnRejected = (context, _) => new(RejectAsync(context.HttpContext, context.Lease));
    }

    /// <summary>
    /// The key of a client address, or null for the machine itself. An IPv6 client owns a whole /64, so that is what counts.
    /// </summary>
    internal static string? KeyOf(IPAddress? address)
    {
        if (address is null)
        {
            return UnknownAddress;
        }

        if (IPAddress.IsLoopback(address))
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            return address.MapToIPv4().ToString();
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? new IPNetwork(new IPAddress([.. address.GetAddressBytes()[..8], .. new byte[8]]), 64).ToString()
            : address.ToString();
    }

    private static string? CallerOf(HttpContext http) =>
        SessionCookie.FindSession(http)?.PrincipalId.Value.ToString("D") ?? AddressOf(http);

    private static string? AddressOf(HttpContext http) => KeyOf(http.Connection.RemoteIpAddress);

    private static RateLimitPartition<string> Limit(string? key, int permits, TimeSpan window) => key is null
        ? RateLimitPartition.GetNoLimiter("")
        : RateLimitPartition.GetFixedWindowLimiter(key, _ => new() { PermitLimit = permits, Window = window });

    private static Task RejectAsync(HttpContext http, RateLimitLease lease)
    {
        var wait = lease.TryGetMetadata(MetadataName.RetryAfter, out var time) ? time : TimeSpan.FromMinutes(1);
        var problem = ApiProblems.Create(http, ProblemCodes.RateLimited) with { RetryAfter = (int)Math.Ceiling(wait.TotalSeconds) };
        if (http.GetEndpoint()?.Metadata.GetMetadata<ApiEndpointAttribute>() is not null)
        {
            return ApiProblems.WriteAsync(http, problem);
        }

        // A person is looking at this one.
        http.Response.StatusCode = problem.Status;
        http.Response.Headers.RetryAfter = $"{problem.RetryAfter}";
        http.Response.ContentType = "text/plain; charset=utf-8";
        var text = http.RequestServices.GetRequiredService<IStringLocalizer<Login>>();
        return http.Response.WriteAsync(text["Throttled", (int)Math.Ceiling(wait.TotalMinutes)], http.RequestAborted);
    }
}
