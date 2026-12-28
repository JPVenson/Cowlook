using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="ScriptRevision">Of the filter the person was shown, as in <see cref="RuleSetDocument.ScriptRevision"/>.</param>
/// <param name="IncludePrevious">Whether that filter keeps running after cowlook's rules. Null leaves the switch as it is.</param>
public sealed record TakeOverRequest([StringLength(100, MinimumLength = 1)] string ScriptRevision, bool? IncludePrevious = null);
