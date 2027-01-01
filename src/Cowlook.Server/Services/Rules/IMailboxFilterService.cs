using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;

namespace Cowlook.Server.Services.Rules;

/// <summary>
/// Rules, automatic replies and forwarding of an account. The mail server holds them as one script, so all changes of an
/// account run one after the other (architecture/08, section 9).
/// </summary>
/// <remarks>
/// <c>ifMatch</c> is the version the caller has seen, or <c>*</c> for any. A change of another document of the same script
/// does not count.
/// </remarks>
/// <exception cref="ResourceNotFoundException">The account is unknown.</exception>
/// <exception cref="FilterException">The mail server or the model refuses.</exception>
/// <exception cref="StaleDocumentException">The document is not the one the caller has seen.</exception>
public interface IMailboxFilterService
{
    /// <param name="refresh">Asks the mail server, instead of answering with what it said last.</param>
    Task<RuleSetDocument> GetRulesAsync(PrincipalScope scope, Guid accountId, bool refresh, CancellationToken cancellationToken);

    /// <param name="wantsPrevious">The filters from before cowlook, instead of the active one.</param>
    Task<RuleScript> GetScriptAsync(PrincipalScope scope, Guid accountId, bool wantsPrevious, CancellationToken cancellationToken);

    Task<RuleSetDocument> ReplaceRulesAsync(
        PrincipalScope scope, Guid accountId, RuleSetUpdate update, string ifMatch, ClientInfo client, CancellationToken cancellationToken);

    /// <summary>Everything the mail server has, for somebody who makes rules of the filters of another program.</summary>
    Task<FilterOverview> ReadAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    /// <summary>Adds what was made of them, and switches them off or not.</summary>
    /// <param name="version">As in <see cref="FilterOverview.Version"/>.</param>
    /// <param name="create">Is asked again if something else in the filter changes meanwhile.</param>
    Task<RuleSetDocument> AdoptAsync(
        PrincipalScope scope, Guid accountId, string version, Func<FilterOverview, AdoptionRequest> create, ClientInfo client, CancellationToken cancellationToken);

    Task<RuleSetDocument> TakeOverAsync(
        PrincipalScope scope, Guid accountId, TakeOverRequest request, ClientInfo client, CancellationToken cancellationToken);

    /// <summary>Hands the mailbox back to the filters from before cowlook.</summary>
    Task<RuleSetDocument> ReleaseAsync(PrincipalScope scope, Guid accountId, string ifMatch, ClientInfo client, CancellationToken cancellationToken);

    /// <summary>Repairs what another program has changed, or goes back to the version before the last change.</summary>
    Task<RuleSetDocument> RestoreAsync(PrincipalScope scope, Guid accountId, string ifMatch, ClientInfo client, CancellationToken cancellationToken);

    Task<AutomaticReplyDocument> GetAutomaticReplyAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    Task<AutomaticReplyDocument> SetAutomaticReplyAsync(
        PrincipalScope scope, Guid accountId, AutomaticReplyUpdate update, string ifMatch, ClientInfo client, CancellationToken cancellationToken);

    Task<ForwardingDocument> GetForwardingAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    Task<ForwardingDocument> SetForwardingAsync(
        PrincipalScope scope, Guid accountId, ForwardingUpdate update, string ifMatch, ClientInfo client, CancellationToken cancellationToken);

    /// <summary>Reads the filter and brings it up to date after a change of folders or addresses. For jobs.</summary>
    /// <param name="onlyIfUsed">Leaves a mailbox alone for which cowlook has never written a filter.</param>
    Task RefreshAsync(AccountScope scope, bool onlyIfUsed, CancellationToken cancellationToken);
}
