namespace Cowlook.Providers.Sieve.Script;

/// <summary>Targets of the actions that name no folder.</summary>
internal sealed record ScriptFolders(string? Trash = null, string? Junk = null);
