using Cowlook.Contracts;
using Cowlook.Core.Dmarc;
using Microsoft.Extensions.Caching.Memory;

namespace Cowlook.Server.Services.Dmarc;

/// <summary>Looks whether the DNS says what it has to say, so that reports come at all.</summary>
internal sealed class DmarcRecordCheck(IDnsTexts dns, IMemoryCache cache)
{
    /// <summary>A domain below another one without an entry of its own gets that of the one above.</summary>
    private const int MostParents = 4;

    private const string Mark = "v=DMARC1";
    private static readonly TimeSpan Remembered = TimeSpan.FromMinutes(5);

    /// <param name="address">Where the reports should go, or null if nobody has said that yet.</param>
    public async Task<DmarcRecordState> FindAsync(string domain, string? address, CancellationToken cancellationToken)
    {
        var key = (typeof(DmarcRecordCheck), domain, address);
        if (cache.TryGetValue<DmarcRecordState>(key, out var known) && known is not null)
        {
            return known;
        }

        var state = await LookUpAsync(domain, address, cancellationToken);
        return state.State == "unknown" ? state : cache.Set(key, state, Remembered);
    }

    private static string NameOf(string domain) => $"_dmarc.{domain}";

    private async Task<DmarcRecordState> LookUpAsync(string domain, string? address, CancellationToken cancellationToken)
    {
        var place = domain;
        for (var step = 0; step <= MostParents && place.Contains('.'); step++, place = place[(place.IndexOf('.', StringComparison.Ordinal) + 1)..])
        {
            if (await dns.FindAsync(NameOf(place), cancellationToken) is not { } texts)
            {
                return new("unknown", NameOf(domain), null);
            }

            if (texts.Select(DmarcRecordText.Read).FirstOrDefault(text => text is not null) is { } found)
            {
                return address is null ? new("ok", NameOf(place), found.Text) : await CheckAddressAsync(place, found, address, cancellationToken);
            }
        }

        return new("missing", NameOf(domain), null, address is null ? null : $"{Mark}; p=none; rua=mailto:{address}");
    }

    private async Task<DmarcRecordState> CheckAddressAsync(string domain, DmarcRecordText found, string address, CancellationToken cancellationToken)
    {
        if (!found.Reports.Contains(address))
        {
            return new("addressMissing", NameOf(domain), found.Text, WithAddress(found.Text, address));
        }

        var target = address.Split('@')[^1];
        if (DmarcDomains.AreRelated(target, domain))
        {
            return new("ok", NameOf(domain), found.Text);
        }

        // Otherwise anybody could have the reports about their domain sent to strangers (RFC 9990, section 4).
        var consent = $"{domain}._report._dmarc.{target}";
        return await dns.FindAsync(consent, cancellationToken) switch
        {
            null => new("unknown", NameOf(domain), found.Text),
            var texts when texts.Any(text => text.TrimStart().StartsWith(Mark, StringComparison.Ordinal)) => new("ok", NameOf(domain), found.Text),
            _ => new("notAuthorized", NameOf(domain), found.Text, Mark, consent)
        };
    }

    private static string WithAddress(string text, string address)
    {
        var parts = text.Split(';').Select(part => part.Trim()).Where(part => part.Length > 0).ToList();
        var index = parts.FindIndex(part => part.Split('=')[0].Trim().Equals("rua", StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            parts[index] += $",mailto:{address}";
        }
        else
        {
            parts.Add($"rua=mailto:{address}");
        }

        return string.Join("; ", parts);
    }
}
