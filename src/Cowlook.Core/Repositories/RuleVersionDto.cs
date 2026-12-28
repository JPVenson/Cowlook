using Cowlook.Core.Rules;

namespace Cowlook.Core.Repositories;

/// <summary>What cowlook remembers of the filter of an account. The filter itself is at the mail server (D-22).</summary>
/// <param name="WrittenRevision">Revision of cowlook's last write, or null if it has written nothing yet.</param>
/// <param name="Written">That write itself, in case another program spoils it.</param>
/// <param name="Previous">The one version before the last change a person has made (D-109).</param>
/// <param name="RedirectTargets">Where mail was sent on to when somebody looked last. A new one goes into the audit log.</param>
public sealed record RuleVersionDto(
    string? WrittenRevision, StoredScript? Written, StoredScript? Previous, IReadOnlyList<string> RedirectTargets)
{
    public static RuleVersionDto None { get; } = new(null, null, null, []);
}
