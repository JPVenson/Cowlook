namespace Cowlook.Contracts;

/// <param name="Kind">Always <c>sieve</c> in this release.</param>
/// <param name="State">A constant of <see cref="RuleStates"/>.</param>
/// <param name="ScriptName">Name of cowlook's own script.</param>
/// <param name="ActiveScriptName">The script that filters mail now, or null.</param>
public sealed record RuleBackEnd(string Kind, string State, string ScriptName, string? ActiveScriptName);
