namespace Cowlook.Server.Services.Development;

public interface IDevelopmentSignInService
{
    /// <summary>Signs in the fictional user of the preview.</summary>
    Task<CreatedSession> SignInAsync(bool isSharedComputer, CancellationToken cancellationToken);
}
