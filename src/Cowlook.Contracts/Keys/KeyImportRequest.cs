using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="File">A PKCS#12 file, certificates, or OpenPGP keys.</param>
/// <param name="Password">Of the file, for an own key.</param>
/// <param name="Passphrase">Protects an own key from now on. Null for keys of other people.</param>
public sealed record KeyImportRequest(
    [Required, ItemCount(KeyImportRequest.MaxBytes, 1)] byte[] File, [StringLength(200)] string? Password = null, [StringLength(200, MinimumLength = KeyImportRequest.ShortestPassphrase)] string? Passphrase = null)
{
    public const int MaxBytes = 256 * 1024;
    public const int ShortestPassphrase = 8;
}
