namespace Cowlook.Core.Cryptography;

public enum SignatureState
{
    /// <summary>The text is what the key has signed. Whose key that is has to be judged by somebody else.</summary>
    Valid,

    /// <summary>The text or the signature has been changed.</summary>
    Altered,

    /// <summary>The public key is not known.</summary>
    UnknownKey,

    /// <summary>The key had ended or was revoked when it signed.</summary>
    Expired,

    /// <summary>The signature cannot be read.</summary>
    Unreadable
}
