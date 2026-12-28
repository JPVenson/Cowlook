namespace Cowlook.Core.Broker;

/// <summary>
/// Clears away app passwords of this installation at mailcow. Only the operator can ask for it, and the server cannot: with it a
/// stolen server could take everybody's access away.
/// </summary>
public interface IGrantSweeper
{
    /// <param name="isEverywhere">
    /// Goes through every mailbox of mailcow instead of those the broker knows, and takes the app passwords in use as well.
    /// Whoever is signed in then has to sign in again.
    /// </param>
    Task<SweepResult> SweepAsync(bool isEverywhere, CancellationToken cancellationToken);
}
