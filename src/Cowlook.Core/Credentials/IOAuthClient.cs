using Cowlook.Core.Errors;

namespace Cowlook.Core.Credentials;

/// <summary>Speaks to the sign-in service of a provider (RFC 6749 with RFC 7636).</summary>
public interface IOAuthClient
{
    /// <summary>Where the browser of the person goes to agree.</summary>
    /// <param name="challenge">SHA-256 of the verifier, base64url.</param>
    /// <param name="address">Fills in the name if it is known already.</param>
    Uri CreateAddress(string backEndId, string state, string challenge, string? address);

    /// <summary>Turns the one-time code into tokens for mail.</summary>
    /// <exception cref="CredentialRefusedException">The code is not valid, or something that is needed was not agreed to.</exception>
    /// <exception cref="BackEndUnavailableException">The provider did not answer, or does not accept this installation.</exception>
    Task<OAuthGrant> RedeemAsync(string backEndId, string code, string verifier, CancellationToken cancellationToken);

    /// <summary>Gets a new access token.</summary>
    /// <exception cref="CredentialRefusedException">The person has to sign in there again.</exception>
    /// <exception cref="BackEndUnavailableException">The provider did not answer, or does not accept this installation.</exception>
    Task<OAuthGrant> RefreshAsync(string backEndId, string refreshToken, CredentialUse use, CancellationToken cancellationToken);
}
