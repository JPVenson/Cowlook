using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services.Mail;

/// <summary>
/// The address of the page that asks before somebody follows a suspicious link. It is sealed, so that nobody else can make cowlook show a page
/// that leads somewhere.
/// </summary>
internal sealed class LeaveAddress(IDataProtectionProvider protection)
{
    public const string Path = "leave";
    private const int LongestText = 200;

    private readonly IDataProtector _protector = protection.CreateProtector("Cowlook.LeaveLink.v1");

    public string Create(LeaveLink link)
    {
        var shown = link.Shown.Trim();
        return $"{Path}?to={Base64Url.EncodeToString(_protector.Protect(JsonSerializer.SerializeToUtf8Bytes(link with { Shown = shown.Length > LongestText ? $"{shown[..LongestText]}…" : shown })))}";
    }

    /// <returns>Null for an address cowlook has not made, or whose key is gone.</returns>
    public LeaveLink? Read(string? sealedLink)
    {
        try
        {
            return sealedLink is null ? null : JsonSerializer.Deserialize<LeaveLink>(_protector.Unprotect(Base64Url.DecodeFromChars(sealedLink)));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or JsonException)
        {
            return null;
        }
    }
}
