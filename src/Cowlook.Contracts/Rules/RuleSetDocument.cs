namespace Cowlook.Contracts;

/// <summary>The rules of an account and everything around them (architecture/08).</summary>
/// <param name="Etag">Version of the rules and of the switch for the previous filters.</param>
/// <param name="ScriptRevision">The filter that is active at the mail server, or <c>none</c>. Taking over names it.</param>
/// <param name="IsStale">The mail server does not answer. This is what it said last.</param>
/// <param name="Items">In the order in which they run.</param>
/// <param name="PreviousScript">The filters that were active before cowlook, or null if there were none.</param>
/// <param name="HasPreviousVersion">Whether <c>actions/restore</c> can go back to the version before the last change.</param>
/// <param name="RedirectTargets">Where mail is sent on to at the moment, by a rule or by the forwarding.</param>
/// <param name="AutomaticReply">Set as long as the automatic reply of cowlook is switched on, also before it begins and after it has ended.</param>
/// <param name="Warnings">What concerns all rules: <c>two-replies</c>, <c>regeneration-pending</c>, <c>unreadable-script</c>.</param>
public sealed record RuleSetDocument(
    Guid AccountId,
    string Etag,
    string ScriptRevision,
    RuleBackEnd Backend,
    bool IsStale,
    IReadOnlyList<RuleEntry> Items,
    PreviousScriptInfo? PreviousScript,
    bool HasPreviousVersion,
    IReadOnlyList<RedirectTargetInfo> RedirectTargets,
    IReadOnlyList<string> Warnings,
    RuleAbilities Abilities,
    ReplyPeriod? AutomaticReply = null);
