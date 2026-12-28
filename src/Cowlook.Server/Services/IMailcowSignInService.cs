using Cowlook.Core.Broker;

namespace Cowlook.Server.Services;

/// <summary>Sign-in through mailcow (architecture/03, section 4).</summary>
public interface IMailcowSignInService
{
    /// <summary>Prepares the way to mailcow.</summary>
    /// <param name="correlation">The secret this browser already has from another tab, or null.</param>
    Task<StartedSignIn> StartAsync(string? returnPath, bool isSharedComputer, string? correlation, CancellationToken cancellationToken);

    /// <summary>Turns what mailcow sent back into a session.</summary>
    /// <exception cref="SignInRefusedException">There is a reason not to let the person in.</exception>
    Task<CompletedSignIn> CompleteAsync(
        string? state, string? code, string? correlation, ClientInfo client, CancellationToken cancellationToken);
}
