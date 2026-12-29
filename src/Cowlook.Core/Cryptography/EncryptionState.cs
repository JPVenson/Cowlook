namespace Cowlook.Core.Cryptography;

public enum EncryptionState
{
    /// <summary>It was not encrypted.</summary>
    None,
    Opened,

    /// <summary>One of the own keys fits, but it is locked.</summary>
    Locked,

    /// <summary>It was encrypted for other keys.</summary>
    NoKey,

    /// <summary>The key fits, but what came out was damaged, not protected against changes, or too large.</summary>
    Failed
}
