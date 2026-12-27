using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Configuration;
using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Configuration;

/// <summary>The data-protection keys. They live in a directory of their own, so that cookies outlive a restart.</summary>
internal static class KeyRing
{
    public static void Add(IServiceCollection services, KeyRingOptions options)
    {
        var protection = services.AddDataProtection().SetApplicationName("cowlook")
            .PersistKeysToFileSystem(new DirectoryInfo(options.Directory));
        if (options.Certificate is { } file)
        {
            protection.ProtectKeysWithCertificate(X509CertificateLoader.LoadPkcs12FromFile(
                file.Path, options.CertificatePassword is null ? null : SecretReader.Read(options.CertificatePassword)));
        }
    }
}
