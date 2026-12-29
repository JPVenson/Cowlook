namespace Cowlook.Cryptography;

/// <summary>Encrypted data can be compressed, so a small message may become a huge one.</summary>
internal static class ProtectionLimits
{
    public const int MaxMessage = 128 * 1024 * 1024;
    public const int MaxInlineText = 4 * 1024 * 1024;

    /// <summary>A message is signed, then encrypted. More than this is a trick.</summary>
    public const int MaxLayers = 4;
}
