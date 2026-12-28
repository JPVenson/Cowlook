using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Cowlook.Integration.Tests;

/// <summary>What a person does on the pages of the real mailcow of scripts/mailcow-rig.sh.</summary>
internal sealed partial class RigBrowser(HttpMessageHandler handler) : IDisposable
{
    private const string Password = "rig-only-Passw0rd";
    private const string SecondFactorSecret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";

    private readonly HttpClient _http = new(handler) { BaseAddress = RigInstallation.Mailcow, DefaultRequestHeaders = { { "User-Agent", "Mozilla/5.0 rig" } } };

    /// <summary>Signs in at mailcow, with the second factor if it asks, and confirms.</summary>
    /// <returns>The address outside of mailcow it leads to, or null if it does not leave mailcow.</returns>
    public async Task<Uri?> ConfirmAsync(Uri authorization, string mailbox, bool hasSecondFactor = true)
    {
        var (page, leaves) = await GoAsync(authorization.PathAndQuery);
        if (page.Contains("name=\"pass_user\"", StringComparison.Ordinal))
        {
            (page, leaves) = await GoAsync("/", new() { ["login_user"] = mailbox, ["pass_user"] = Password, ["csrf_token"] = TokenOf(page) });
        }

        if (page.Contains("verify_tfa_login", StringComparison.Ordinal))
        {
            if (!hasSecondFactor)
            {
                // Somebody who knows the password only goes straight to the page that would let cowlook in.
                (page, leaves) = await GoAsync(authorization.PathAndQuery);
                return page.Contains("name=\"authorized\"", StringComparison.Ordinal) ? authorization : leaves;
            }

            (page, leaves) = await GoAsync("/", new()
            {
                ["verify_tfa_login"] = "", ["tfa_method"] = "totp", ["id"] = SecondFactor().Match(page).Groups[1].Value,
                ["token"] = CreateCode(DateTimeOffset.UtcNow), ["csrf_token"] = TokenOf(page)
            });
        }

        if (page.Contains("name=\"authorized\"", StringComparison.Ordinal))
        {
            (_, leaves) = await GoAsync(authorization.PathAndQuery, new() { ["authorized"] = "1", ["csrf_token"] = TokenOf(page) });
        }

        return leaves;
    }

    public void Dispose() => _http.Dispose();

    private async Task<(string Page, Uri? Leaves)> GoAsync(string address, Dictionary<string, string>? form = null)
    {
        for (var step = 0; step < 10; step++)
        {
            using var response = form is null ? await _http.GetAsync(address) : await _http.PostAsync(address, new FormUrlEncodedContent(form));
            form = null;
            if (response.Headers.Location is not { } location)
            {
                return (await response.Content.ReadAsStringAsync(), null);
            }

            var next = new Uri(new Uri(RigInstallation.Mailcow, address), location);
            if (next.Host != RigInstallation.Mailcow.Host)
            {
                return ("", next);
            }

            address = next.PathAndQuery;
        }

        throw new InvalidOperationException("mailcow redirects in circles.");
    }

    /// <summary>mailcow's script puts the token into each form.</summary>
    private static string TokenOf(string page) => FormToken().Match(page).Groups[1].Value;

    /// <summary>RFC 6238 with the usual 30 seconds and six digits.</summary>
    private static string CreateCode(DateTimeOffset now)
    {
        var bits = string.Concat(SecondFactorSecret.Select(sign => Convert.ToString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(sign), 2).PadLeft(5, '0')));
        var key = bits.Chunk(8).Where(chunk => chunk.Length == 8).Select(chunk => Convert.ToByte(new string(chunk), 2)).ToArray();
        var counter = BitConverter.GetBytes(now.ToUnixTimeSeconds() / 30);
        Array.Reverse(counter);
#pragma warning disable CA5350 // The algorithm is part of the standard.
        var hash = HMACSHA1.HashData(key, counter);
#pragma warning restore CA5350
        var offset = hash[^1] & 15;
        var number = (((hash[offset] & 127) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3]) % 1_000_000;
        return number.ToString("D6", CultureInfo.InvariantCulture);
    }

    [GeneratedRegex("""value="([0-9a-f]{64})">'\)\.attr\('name', 'csrf_token'""")]
    private static partial Regex FormToken();

    [GeneratedRegex("""totp-authenticator-selection.*?value="([0-9]+)"\s*""", RegexOptions.Singleline)]
    private static partial Regex SecondFactor();
}
