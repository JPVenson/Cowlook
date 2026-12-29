namespace Cowlook.Core.Credentials;

/// <summary>What the provider gave for the consent of a person, or for a refresh token.</summary>
/// <param name="AccessToken">For one <see cref="CredentialUse"/>, and for an hour or so.</param>
/// <param name="RefreshToken">Null if the former one stays valid.</param>
/// <param name="Address">Of the mailbox. Null after a refresh.</param>
public sealed record OAuthGrant(string AccessToken, DateTimeOffset ExpiresAt, string? RefreshToken, string? Address = null, string? Name = null)
{
    /// <summary>Never prints a token.</summary>
    public override string ToString() => $"{nameof(OAuthGrant)} until {ExpiresAt:O}";
}
