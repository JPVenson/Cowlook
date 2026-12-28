using System.Globalization;
using System.Security.Cryptography;
using Cowlook.Core.Identifiers;
using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services.Mail;

/// <summary>
/// Addresses of proxied pictures. They hold the target encrypted, work for one person and end after a while. They are made only
/// where pictures may be shown, so having one is the permission.
/// </summary>
internal sealed class RemoteImageAddress(IDataProtectionProvider protection)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(2);
    private readonly ITimeLimitedDataProtector _protector = protection.CreateProtector("Cowlook.RemoteContent.v1").ToTimeLimitedDataProtector();

    public string Protect(PrincipalScope scope, string target) =>
        _protector.Protect(string.Create(CultureInfo.InvariantCulture, $"{scope.PrincipalId.Value:N} {target}"), Lifetime);

    /// <returns>The target, or null if the address is made up, too old or somebody else's.</returns>
    public Uri? TryRead(PrincipalScope scope, string token)
    {
        try
        {
            var parts = _protector.Unprotect(token).Split(' ', 2);
            return parts[0] == scope.PrincipalId.Value.ToString("N") && Uri.TryCreate(parts[1], UriKind.Absolute, out var target) ? target : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
