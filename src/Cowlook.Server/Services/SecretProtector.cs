using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services;

/// <summary>Encrypts passwords for the store. Without the key ring a copy of the database reveals nothing.</summary>
/// <param name="purpose">What was encrypted for one purpose cannot be read for another.</param>
internal abstract class SecretProtector(IDataProtectionProvider protection, string purpose)
{
    private readonly IDataProtector _protector = protection.CreateProtector(purpose);

    public byte[] Protect(string secret) => _protector.Protect(Encoding.UTF8.GetBytes(secret));

    /// <returns>The secret, or null if the key ring it was encrypted with is gone.</returns>
    public string? TryUnprotect(byte[] protectedSecret)
    {
        try
        {
            return Encoding.UTF8.GetString(_protector.Unprotect(protectedSecret));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
