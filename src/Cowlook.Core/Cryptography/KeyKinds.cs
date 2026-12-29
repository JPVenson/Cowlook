namespace Cowlook.Core.Cryptography;

/// <summary>The two ways in which mail is signed and encrypted.</summary>
public static class KeyKinds
{
    /// <summary>S/MIME: certificates that an authority has issued.</summary>
    public const string SecureMime = "smime";

    /// <summary>OpenPGP: keys that people make themselves.</summary>
    public const string OpenPgp = "openpgp";
}
