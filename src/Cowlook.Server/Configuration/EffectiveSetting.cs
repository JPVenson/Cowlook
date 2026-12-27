namespace Cowlook.Server.Configuration;

/// <param name="Value">Null if the key is absent and has no default.</param>
/// <param name="Source">Null for a default.</param>
internal sealed record EffectiveSetting(string Key, string? Value, string? Source);
