namespace Cowlook.Core.Configuration;

/// <summary>The data-protection key ring.</summary>
/// <param name="Certificate">Encrypts the key files, or null.</param>
public sealed record KeyRingOptions(string Directory, SecretFile? Certificate, SecretFile? CertificatePassword);
