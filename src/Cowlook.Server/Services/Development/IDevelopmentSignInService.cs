namespace Cowlook.Server.Services.Development;

public interface IDevelopmentSignInService
{
    /// <summary>Signs in with address and password at the plain mail server of the development environment (WP-108).</summary>
    /// <returns>Null if the mail server refuses them.</returns>
    Task<CreatedSession?> SignInAsync(string address, string password, SessionRequest request, CancellationToken cancellationToken);
}
