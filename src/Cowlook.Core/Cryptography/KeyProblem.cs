namespace Cowlook.Core.Cryptography;

/// <summary>Why a file with keys could not be used.</summary>
public enum KeyProblem
{
    /// <summary>It holds no key that can be read.</summary>
    Unreadable,
    WrongPassword,

    /// <summary>It holds only the public half.</summary>
    NoSecret,

    /// <summary>The key can neither sign nor decrypt, or belongs to no address.</summary>
    Unusable
}
