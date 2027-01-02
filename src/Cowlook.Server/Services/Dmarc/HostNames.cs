using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Caching.Memory;

namespace Cowlook.Server.Services.Dmarc;

/// <summary>Names of servers, as their operators have put them into the DNS. Nice to have, so nobody waits long for them: what comes late is there the next time.</summary>
internal sealed class HostNames(IMemoryCache cache)
{
    private const int Most = 50;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1.5), Remembered = TimeSpan.FromHours(12);

    public async Task<IReadOnlyDictionary<string, string>> FindAsync(IEnumerable<string> addresses, CancellationToken cancellationToken)
    {
        var asked = addresses.Distinct().Take(Most).ToDictionary(address => address, address => cache.GetOrCreate((typeof(HostNames), address), entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Remembered;
            return LookUpAsync(address);
        })!);
        await Task.WhenAny(Task.WhenAll(asked.Values), Task.Delay(Patience, cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        return asked.Where(entry => entry.Value is { IsCompletedSuccessfully: true, Result: not null }).ToDictionary(entry => entry.Key, entry => entry.Value.Result!);
    }

    private static async Task<string?> LookUpAsync(string address)
    {
        try
        {
            return await Dns.GetHostEntryAsync(address) is { HostName: { Length: > 0 and <= 253 } name } && name != address && Uri.CheckHostName(name) == UriHostNameType.Dns ? name.TrimEnd('.') : null;
        }
        catch (Exception exception) when (exception is SocketException or ArgumentException)
        {
            return null;
        }
    }
}
