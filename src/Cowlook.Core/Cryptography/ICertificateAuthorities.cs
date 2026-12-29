namespace Cowlook.Core.Cryptography;

/// <summary>The authorities whose certificates count as proven.</summary>
public interface ICertificateAuthorities
{
    /// <summary>Certificates in binary form.</summary>
    IReadOnlyList<ReadOnlyMemory<byte>> List();
}
