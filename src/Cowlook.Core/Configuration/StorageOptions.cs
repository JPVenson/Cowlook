namespace Cowlook.Core.Configuration;

/// <param name="RootDirectory">Holds configuration, secrets and keys, and the directory for everything else.</param>
/// <param name="ConnectionString">Without the password.</param>
/// <param name="BlobQuota">Cached bodies and attachments of all accounts, in bytes.</param>
/// <param name="MinFreeSpace">Below this many bytes nothing more is cached.</param>
public sealed record StorageOptions(
    string RootDirectory, string ConnectionString, SecretFile PasswordFile, long BlobQuota, long MinFreeSpace)
{
    /// <summary>The only place the server writes to, besides the keys. In a container everything else can be read-only.</summary>
    public string DataDirectory => $"{RootDirectory}/data";
}
