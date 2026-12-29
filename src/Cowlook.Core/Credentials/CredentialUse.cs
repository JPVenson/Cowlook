namespace Cowlook.Core.Credentials;

/// <summary>What a credential is for. A password is the same for everything, an access token is good for one of them only.</summary>
public enum CredentialUse
{
    Mail,
    Calendar
}
