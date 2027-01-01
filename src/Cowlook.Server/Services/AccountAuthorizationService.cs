using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

internal sealed class AccountAuthorizationService(
    IPendingAuthorizationRepository pending, IAccountRepository accounts, IUnitOfWork unitOfWork, IAccountLinkService links, IOAuthClient provider, AuthorizationProtector protector, MailServers servers,
    PublicAddress address, TimeProvider clock) : IAccountAuthorizationService
{
    public static readonly TimeSpan TimeLimit = TimeSpan.FromMinutes(10);

    public async Task<StartedAuthorization> StartAsync(PrincipalScope scope, AccountAuthorizeRequest request, string? correlation, CancellationToken cancellationToken)
    {
        var account = request.AccountId is { } id
            ? (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == id && !account.IsPrimary) ?? throw new ResourceNotFoundException("account") : null;
        var server = servers.Linkable.FirstOrDefault(server => server.Id == (account?.BackEndId ?? request.BackendId) && server.OAuth is not null) ?? throw new ResourceNotFoundException("back end");
        var (state, verifier) = (OneTimeSecret.Create(), OneTimeSecret.Create());
        correlation = correlation is { Length: OneTimeSecret.Length } ? correlation : OneTimeSecret.Create();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        pending.Add(OneTimeSecret.Hash(state), new(server.Id, "/", IsSharedComputer: false, OneTimeSecret.Hash(correlation), clock.GetUtcNow() + TimeLimit,
            scope.PrincipalId.Value, account?.Id.Value, protector.Protect(verifier)));
        await transaction.CommitAsync(cancellationToken);
        return new(provider.CreateAddress(server.Id, address.Mark(state), Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), account?.Address), correlation);
    }

    public async Task CompleteAsync(PrincipalScope scope, string backEndId, string? state, string? code, string? refusal, string? correlation, CancellationToken cancellationToken)
    {
        state = ReturnRelay.Unmark(state);

        // Used up in any case, so that nobody can come back with the same address twice.
        if (state is not { Length: OneTimeSecret.Length } || await pending.TakeAsync(OneTimeSecret.Hash(state), cancellationToken) is not { } authorization
            || correlation is not { Length: OneTimeSecret.Length } || authorization.BackEndId != backEndId || authorization.PrincipalId != scope.PrincipalId.Value || clock.GetUtcNow() >= authorization.ExpiresAt
            || !OneTimeSecret.Matches(correlation, authorization.CorrelationHash) || protector.TryUnprotect(authorization.ProtectedVerifier ?? []) is not { } verifier)
        {
            throw new RequestRefusedException(AccountLinkResults.StateInvalid);
        }

        if (refusal is not null || code is not { Length: > 0 and <= 4096 })
        {
            throw new RequestRefusedException(AccountLinkResults.ConsentMissing, refusal);
        }

        OAuthGrant grant;
        try
        {
            grant = await provider.RedeemAsync(backEndId, code, verifier, cancellationToken);
        }
        catch (CredentialRefusedException exception)
        {
            throw new RequestRefusedException(AccountLinkResults.ConsentMissing, exception.Message);
        }

        await links.AcceptAsync(scope, authorization.AccountId, backEndId, grant, cancellationToken);
    }
}
