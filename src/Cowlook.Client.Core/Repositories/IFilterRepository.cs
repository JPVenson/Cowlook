using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

/// <remarks>The <c>etag</c> of a write is the version it is based on, or <c>*</c> for any.</remarks>
public interface IFilterRepository
{
    /// <param name="refresh">Has the server ask the mail server, instead of answering with what it knows.</param>
    Task<RuleSetDocument> GetRulesAsync(Guid accountId, bool refresh, CancellationToken cancellationToken);

    Task<RuleSetDocument> SaveRulesAsync(Guid accountId, RuleSetUpdate update, string etag, CancellationToken cancellationToken);

    Task<RuleMatches> FindMatchesAsync(Guid accountId, RuleMatchRequest request, CancellationToken cancellationToken);

    Task<RuleScript> GetScriptAsync(Guid accountId, bool wantsPrevious, CancellationToken cancellationToken);

    Task<RuleSetDocument> TakeOverAsync(Guid accountId, TakeOverRequest request, CancellationToken cancellationToken);

    Task<RuleSetDocument> ReleaseAsync(Guid accountId, string etag, CancellationToken cancellationToken);

    Task<RuleSetDocument> RestoreAsync(Guid accountId, string etag, CancellationToken cancellationToken);

    Task<AutomaticReplyDocument> GetReplyAsync(Guid accountId, CancellationToken cancellationToken);

    Task<AutomaticReplyDocument> SaveReplyAsync(Guid accountId, AutomaticReplyUpdate update, string etag, CancellationToken cancellationToken);

    Task<ForwardingDocument> GetForwardingAsync(Guid accountId, CancellationToken cancellationToken);

    Task<ForwardingDocument> SaveForwardingAsync(Guid accountId, ForwardingUpdate update, string etag, CancellationToken cancellationToken);
}
