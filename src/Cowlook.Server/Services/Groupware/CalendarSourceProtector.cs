using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Encrypts addresses and passwords of calendar sources for the store.</summary>
internal sealed class CalendarSourceProtector(IDataProtectionProvider protection)
{
    private readonly IDataProtector _protector = protection.CreateProtector("Cowlook.CalendarSource.Access.v1");

    public byte[] Protect(CalendarSourceAccess access) => _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(access));

    /// <returns>Null if the key ring it was encrypted with is gone.</returns>
    public CalendarSourceAccess? TryUnprotect(byte[] protectedAccess)
    {
        try
        {
            return JsonSerializer.Deserialize<CalendarSourceAccess>(_protector.Unprotect(protectedAccess));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
