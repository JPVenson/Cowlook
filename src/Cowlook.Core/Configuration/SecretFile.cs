namespace Cowlook.Core.Configuration;

/// <summary>Where a secret is. The value is read when it is needed and never kept in the options.</summary>
/// <param name="Key">The configuration key, for messages.</param>
public sealed record SecretFile(string Key, string Path);
