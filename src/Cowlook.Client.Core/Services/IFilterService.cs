using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// Rules, automatic replies and forwarding of the mailbox. A change of the list of rules is shown at once and taken back if
/// the server refuses it.
/// </summary>
public interface IFilterService
{
    event Action? Changed;

    /// <summary>Whose rules these are.</summary>
    Guid AccountId { get; }

    /// <summary>Goes on with the rules of another account. What was read of the former one is forgotten.</summary>
    void SelectAccount(Guid accountId);

    /// <summary>Null until somebody has asked for it.</summary>
    RuleSetDocument? Rules { get; }

    AutomaticReplyDocument? Reply { get; }

    ForwardingDocument? Forwarding { get; }

    /// <summary>Whether cowlook's own filter is in force, or none is, so that something can be changed.</summary>
    bool CanEdit { get; }

    bool IsLoading { get; }

    bool IsSaving { get; }

    /// <summary>Of the last read or write, or null if it went well.</summary>
    FilterFailure? Failure { get; }

    void ForgetFailure();

    /// <summary>Has the mail server asked for everything.</summary>
    Task LoadAsync();

    /// <summary>Reads what the server knows about the rules, without having the mail server asked, and follows it from now on.</summary>
    Task WatchAsync();

    /// <summary>Reads again what the server has announced as changed, if anybody has looked at it before.</summary>
    /// <param name="type"><see cref="StateTypes.Rules"/> or <see cref="StateTypes.MailboxSettings"/>.</param>
    Task NoteChangedAsync(string type);

    /// <summary>Switches the automatic reply off and keeps its texts for the next time.</summary>
    Task<bool> StopReplyAsync();

    /// <summary>Somebody has read that their mail is sent on. It is said again in the next session, because a stranger may have set it.</summary>
    bool IsForwardingNoted { get; set; }

    /// <summary>Saves the whole list. Changes that come while one is on its way go together in the next request.</summary>
    /// <param name="includePrevious">The switch of the previous filters, or null to leave it.</param>
    /// <returns>Whether it was saved.</returns>
    Task<bool> SaveRulesAsync(IReadOnlyList<RuleEntry> items, bool? includePrevious = null);

    /// <summary>Saves one rule. A new one goes to the end of the list.</summary>
    Task<bool> SaveRuleAsync(RuleEntry rule);

    /// <summary>Moves a rule of the list up (-1) or down (1).</summary>
    Task<bool> MoveRuleAsync(RuleEntry rule, int offset);

    /// <returns>Null if it could not be read.</returns>
    Task<RuleScript?> GetScriptAsync(bool wantsPrevious);

    /// <summary>Makes cowlook's filter the active one, instead of the one <see cref="Rules"/> shows.</summary>
    /// <param name="includePrevious">Whether that one keeps running after cowlook's rules, or null to leave the switch.</param>
    Task<bool> TakeOverAsync(bool? includePrevious);

    /// <summary>Hands the mailbox back to the filters from before cowlook.</summary>
    Task<bool> ReleaseAsync();

    /// <summary>Undoes what another program has done, or else the last change.</summary>
    Task<bool> RestoreAsync();

    /// <param name="overwrites">Saves even if somebody else has changed it meanwhile.</param>
    Task<bool> SaveReplyAsync(AutomaticReplyUpdate update, bool overwrites = false);

    /// <inheritdoc cref="SaveReplyAsync"/>
    Task<bool> SaveForwardingAsync(ForwardingUpdate update, bool overwrites = false);

    /// <summary>Sends mail of somebody to Junk from now on, with a rule that grows with every blocked sender.</summary>
    /// <param name="ruleName">For the rule, if there is none yet.</param>
    /// <returns>Whether it is in force.</returns>
    Task<bool> BlockSenderAsync(string address, string ruleName);

    /// <summary>Throws answers to these messages away from now on, with a rule that grows with every conversation somebody ignores.</summary>
    /// <param name="messageIds">As the header of a message has them.</param>
    /// <param name="ruleName">For the rule, if there is none yet.</param>
    /// <returns>Whether it is in force.</returns>
    Task<bool> IgnoreAsync(IReadOnlyCollection<string> messageIds, string ruleName);

    /// <returns>Whether answers to these messages arrive again.</returns>
    Task<bool> StopIgnoringAsync(IReadOnlyCollection<string> messageIds);

    /// <summary>Puts mail of somebody into a folder from now on. There is one rule for each folder, and each sender goes to one.</summary>
    /// <param name="ruleName">For the rule, if there is none yet for this folder.</param>
    /// <returns>Whether it is in force.</returns>
    Task<bool> MoveSenderAsync(string address, Guid folderId, string ruleName);

    /// <summary>Names of the rules that put mail into a folder or into one below it.</summary>
    Task<IReadOnlyList<string>> FindRulesUsingAsync(Guid folderId);
}
