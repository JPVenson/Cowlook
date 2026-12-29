using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Cryptography;

namespace Cowlook.Cryptography;

/// <summary>The authorities the system trusts, as for connections to other servers.</summary>
internal sealed class SystemCertificateAuthorities : ICertificateAuthorities
{
    public IReadOnlyList<ReadOnlyMemory<byte>> List()
    {
        using var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        return [.. store.Certificates.Select(certificate => new ReadOnlyMemory<byte>(certificate.RawData))];
    }
}
