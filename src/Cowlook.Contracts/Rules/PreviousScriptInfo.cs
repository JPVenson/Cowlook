namespace Cowlook.Contracts;

/// <summary>The filters another program had made before cowlook took over. cowlook never changes them.</summary>
/// <param name="IsIncluded">They run after cowlook's rules, for every message no rule has stopped.</param>
/// <param name="IsMissing">They do not exist at the mail server at the moment.</param>
/// <param name="Findings">Words in them that matter here: <c>vacation</c>, <c>redirect</c>, <c>notify</c>.</param>
public sealed record PreviousScriptInfo(string Name, bool IsIncluded, bool IsMissing, IReadOnlyList<string> Findings);
