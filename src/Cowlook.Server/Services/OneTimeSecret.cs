using System.Security.Cryptography;
using System.Text;

namespace Cowlook.Server.Services;

/// <summary>Something that is used once and then worth nothing. The store knows its hash only.</summary>
internal static class OneTimeSecret
{
    /// <summary>Of what <see cref="Create"/> makes.</summary>
    public const int Length = 64;

    public static string Create() => Convert.ToHexString(RandomNumberGenerator.GetBytes(Length / 2));

    public static byte[] Hash(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));

    public static bool Matches(string secret, ReadOnlyMemory<byte> hash) => CryptographicOperations.FixedTimeEquals(Hash(secret), hash.Span);
}
