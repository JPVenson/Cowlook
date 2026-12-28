namespace Cowlook.Core.Rules;

/// <summary>New automatic replies, forwarding or both. What is null stays as it is.</summary>
/// <param name="IncludePrevious">
/// The switch of the previous script, for one step that turns its automatic reply off and cowlook's on (<see cref="FilterError.TwoReplies"/>).
/// </param>
public sealed record MailboxSettingsChange(
    AutomaticReply? AutomaticReply = null,
    MailForwarding? Forwarding = null,
    bool? IncludePrevious = null);
