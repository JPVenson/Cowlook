namespace Cowlook.Core.Credentials;

/// <summary>What an account presents to its mail server.</summary>
/// <param name="GrantId">Tells one password from the next, without revealing either.</param>
/// <param name="BackEndId">The only server it may be shown to.</param>
public sealed record BackEndCredential(string UserName, string Password, string GrantId, string BackEndId)
{
    /// <summary>Never prints the password.</summary>
    public override string ToString() => $"{nameof(BackEndCredential)} {GrantId}";
}
