using System.Net.Http.Json;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpFilterRepository(ApiClient api) : IFilterRepository
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;

    public Task<RuleSetDocument> GetRulesAsync(Guid accountId, bool refresh, CancellationToken cancellationToken) =>
        api.GetAsync($"{Of(accountId)}/{Routes.Rules}?refresh={(refresh ? "true" : "false")}", Contract.RuleSetDocument, cancellationToken);

    public Task<RuleSetDocument> SaveRulesAsync(Guid accountId, RuleSetUpdate update, string etag, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Put, $"{Of(accountId)}/{Routes.Rules}", JsonContent.Create(update, Contract.RuleSetUpdate), Contract.RuleSetDocument, cancellationToken, etag);

    public Task<RuleScript> GetScriptAsync(Guid accountId, bool wantsPrevious, CancellationToken cancellationToken) =>
        api.GetAsync($"{Of(accountId)}/{Routes.RuleScript}?which={(wantsPrevious ? "previous" : "active")}", Contract.RuleScript, cancellationToken);

    public Task<RuleMatches> FindMatchesAsync(Guid accountId, RuleMatchRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Of(accountId)}/{Routes.RuleMatches}", request, Contract.RuleMatchRequest, Contract.RuleMatches, cancellationToken);

    public Task<RuleSetDocument> TakeOverAsync(Guid accountId, TakeOverRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Of(accountId)}/{Routes.RuleTakeOver}", request, Contract.TakeOverRequest, Contract.RuleSetDocument, cancellationToken);

    public Task<RuleSetDocument> ReleaseAsync(Guid accountId, string etag, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Of(accountId)}/{Routes.RuleRelease}", body: null, Contract.RuleSetDocument, cancellationToken, etag);

    public Task<RuleSetDocument> RestoreAsync(Guid accountId, string etag, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Of(accountId)}/{Routes.RuleRestore}", body: null, Contract.RuleSetDocument, cancellationToken, etag);

    public Task<AutomaticReplyDocument> GetReplyAsync(Guid accountId, CancellationToken cancellationToken) =>
        api.GetAsync($"{Of(accountId)}/{Routes.AutomaticReply}", Contract.AutomaticReplyDocument, cancellationToken);

    public Task<AutomaticReplyDocument> SaveReplyAsync(Guid accountId, AutomaticReplyUpdate update, string etag, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Put, $"{Of(accountId)}/{Routes.AutomaticReply}", JsonContent.Create(update, Contract.AutomaticReplyUpdate),
            Contract.AutomaticReplyDocument, cancellationToken, etag);

    public Task<ForwardingDocument> GetForwardingAsync(Guid accountId, CancellationToken cancellationToken) =>
        api.GetAsync($"{Of(accountId)}/{Routes.Forwarding}", Contract.ForwardingDocument, cancellationToken);

    public Task<ForwardingDocument> SaveForwardingAsync(Guid accountId, ForwardingUpdate update, string etag, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Put, $"{Of(accountId)}/{Routes.Forwarding}", JsonContent.Create(update, Contract.ForwardingUpdate),
            Contract.ForwardingDocument, cancellationToken, etag);

    private static string Of(Guid accountId) => $"{Routes.Accounts}/{accountId}";
}
