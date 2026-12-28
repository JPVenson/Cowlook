namespace Cowlook.Core.Rules;

/// <summary>Makes cowlook's script the active one: at the first take-over and after another program took over again.</summary>
/// <param name="ExpectedActiveScript">The active script the user was shown, or null when none is active.</param>
/// <param name="IncludePrevious">
/// Keeps the previous script running after cowlook's rules. Null means yes for a script that becomes the previous one now,
/// and leaves the switch alone otherwise.
/// </param>
public sealed record ActivationRequest(ScriptRef? ExpectedActiveScript, bool? IncludePrevious = null)
{
    /// <summary>cowlook's last version from the store. Used only when its script on the server cannot be read any more.</summary>
    public StoredScript? Fallback { get; init; }
}
