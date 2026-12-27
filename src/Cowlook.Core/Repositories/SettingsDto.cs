namespace Cowlook.Core.Repositories;

/// <param name="Version">Change counter value of the last write.</param>
/// <param name="ExplicitValues">Only what the user chose. Defaults are never stored.</param>
public sealed record SettingsDto(long Version, IReadOnlyDictionary<string, string> ExplicitValues);
