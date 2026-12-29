using Org.BouncyCastle.Bcpg;
using Org.BouncyCastle.Bcpg.OpenPgp;
using Org.BouncyCastle.Cms;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Security;

namespace Cowlook.Cryptography;

/// <summary>What the libraries throw for data that is not what they expect. All of it comes from strangers.</summary>
internal static class Broken
{
    public static bool Matches(Exception exception) => exception is IOException or PgpException or UnsupportedPacketVersionException or CmsException or CryptoException or GeneralSecurityException or ArgumentException or InvalidOperationException
        or ArithmeticException or IndexOutOfRangeException or InvalidCastException or NullReferenceException or NotSupportedException or FormatException;
}
