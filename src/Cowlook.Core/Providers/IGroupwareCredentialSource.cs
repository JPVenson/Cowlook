namespace Cowlook.Core.Providers;

/// <summary>
/// The credential of one account for the purpose "Groupware" (architecture/03, 2.1). It is asked for every request, and the
/// provider keeps no copy of the secret.
/// </summary>
public interface IGroupwareCredentialSource
{
    /// <exception cref="ProviderException">Kind AuthenticationUnavailable: nothing can be presented right now.</exception>
    ValueTask<GroupwareCredential> GetAsync(CancellationToken cancellationToken);

    /// <summary>The server definitively refused this credential. The provider will not send it again.</summary>
    ValueTask ReportRejectedAsync(GroupwareCredential used, CancellationToken cancellationToken);
}
