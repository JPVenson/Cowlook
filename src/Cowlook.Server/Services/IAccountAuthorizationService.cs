using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <summary>Adds mailboxes of providers where people agree in the browser instead of entering a password here (architecture/13, 4.2).</summary>
public interface IAccountAuthorizationService
{
    /// <param name="correlation">Of the cookie, if the browser has one.</param>
    Task<StartedAuthorization> StartAsync(PrincipalScope scope, AccountAuthorizeRequest request, string? correlation, CancellationToken cancellationToken);

    /// <summary>The person has come back. The mailbox is tried before it is added.</summary>
    /// <param name="refusal">Why the provider gives no code.</param>
    /// <exception cref="RequestRefusedException">Nothing was added.</exception>
    /// <exception cref="BackEndUnavailableException">The provider did not answer.</exception>
    Task CompleteAsync(PrincipalScope scope, string backEndId, string? state, string? code, string? refusal, string? correlation, CancellationToken cancellationToken);
}
