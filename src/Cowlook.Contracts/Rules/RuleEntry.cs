using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>One rule. It applies if the conditions hold and no exception does.</summary>
/// <param name="Id">Null for a new rule. The server assigns it.</param>
/// <param name="Match"><c>all</c> or <c>any</c> of the conditions.</param>
/// <param name="StopProcessing">Later rules and the previous filters do not see the message any more.</param>
/// <param name="Warnings">
/// Only in answers: <c>missing-folder</c>, <c>policy-violation</c>, <c>unsupported-on-server</c>.
/// </param>
public sealed record RuleEntry(
    string Name,
    bool Enabled,
    [AllowedValues("all", "any")] string Match,
    [NoNulls] IReadOnlyList<RuleCondition> Conditions,
    [NoNulls] IReadOnlyList<RuleCondition> Exceptions,
    [NoNulls] IReadOnlyList<RuleAction> Actions,
    bool StopProcessing,
    Guid? Id = null,
    IReadOnlyList<string>? Warnings = null);
