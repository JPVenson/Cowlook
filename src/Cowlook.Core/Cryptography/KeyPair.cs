namespace Cowlook.Core.Cryptography;

/// <summary>A key with its secret half.</summary>
/// <param name="Secret">In the clear. It goes to the store only through <see cref="IKeyLibrary.Protect"/>.</param>
public sealed record KeyPair(KeyDescription Description, byte[] Secret);
