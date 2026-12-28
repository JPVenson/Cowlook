namespace Cowlook.Core.Configuration;

/// <summary>Access to mailcow's sign-in and administration. The two secrets belong to the broker alone (D-102).</summary>
/// <param name="InstanceLabel">Part of the name of every app password cowlook creates.</param>
public sealed record MailcowOptions(string ClientId, SecretFile ClientSecretFile, SecretFile ApiKeyFile, string InstanceLabel)
{
    /// <summary>The beginning of the name of every app password cowlook creates.</summary>
    public string AppPasswordName => $"cowlook webmail {InstanceLabel}";
}
