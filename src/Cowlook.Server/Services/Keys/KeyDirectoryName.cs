using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Cowlook.Server.Services.Keys;

/// <summary>Where the key of an address lies in a Web Key Directory: in the directory of its domain, under the hash of the part before the @.</summary>
internal readonly record struct KeyDirectoryName(string Domain, string Hash)
{
    /// <summary>The alphabet of z-base-32, in which the directory writes names.</summary>
    private const string Alphabet = "ybndrfg8ejkmcpqxot1uwisza345h769";

    /// <exception cref="ArgumentException">The domain is none.</exception>
    public static KeyDirectoryName Of(string address)
    {
        var at = address.LastIndexOf('@');
#pragma warning disable CA5350 // The directory names its entries with SHA-1. Nothing depends on its strength.
        return new(new IdnMapping().GetAscii(address[(at + 1)..]).ToLowerInvariant(), Encode(SHA1.HashData(Encoding.UTF8.GetBytes(address[..at].ToLowerInvariant()))));
#pragma warning restore CA5350
    }

    /// <summary>As it is stored.</summary>
    public override string ToString() => $"{Hash}@{Domain}";

    private static string Encode(byte[] data)
    {
        var result = new StringBuilder();
        for (var bit = 0; bit < data.Length * 8; bit += 5)
        {
            var value = data[bit / 8] << 8 | (bit / 8 + 1 < data.Length ? data[bit / 8 + 1] : 0);
            result.Append(Alphabet[value >> (11 - bit % 8) & 31]);
        }

        return result.ToString();
    }
}
