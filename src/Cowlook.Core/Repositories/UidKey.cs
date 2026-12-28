using System.Security.Cryptography;
using System.Text;

namespace Cowlook.Core.Repositories;

/// <summary>Keys from other programs can be longer than an entry of an index may be. Such a key is replaced by its hash.</summary>
public static class UidKey
{
    private const int MaxLength = 200;

    public static string From(string text) => text.Length <= MaxLength && !text.StartsWith("sha256:", StringComparison.Ordinal)
        ? text
        : "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
