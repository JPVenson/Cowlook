namespace Cowlook.Providers.Sieve.Protocol;

/// <summary>What the server thinks of a script.</summary>
/// <param name="Text">Errors when it refused the script, else its warnings or an empty text.</param>
internal sealed record SieveCheckResult(bool IsAccepted, string Text);
